const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { execution, controllerOperation, CHECKS, GATE, JOBS, WINDOWS_12_JOBS, DELIVERY_JOBS, UNIT_PR_JOBS,
  PARALLEL_PR_JOBS, PARALLEL_MAIN_JOBS, PREDECESSOR_WORKFLOWS,
  workflowJobs, requiredJobsState, terminalJobs } = require('./policy.cjs');
const root = path.resolve(__dirname, '..', '..');
const read = name => fs.readFileSync(path.join(root, name), 'utf8').replaceAll('\r\n', '\n');
const ci = process.env.KORA_QUEUE_WORKFLOW_TEST_PATH
  ? fs.readFileSync(process.env.KORA_QUEUE_WORKFLOW_TEST_PATH, 'utf8').replaceAll('\r\n', '\n')
  : read('.github/workflows/ci.yml');
const controller = read('.github/workflows/merge-queue.yml');
const timer = read('.github/workflows/merge-queue-timer.yml');
const deferredWake = read('.github/workflows/merge-queue-deferred-wake.yml');
const coverage = read('.github/workflows/coverage-comment.yml');
const AsyncFunction = Object.getPrototypeOf(async function () {}).constructor;

function job(name) {
  const match = ci.match(new RegExp(`\\n  ${name}:\\n([\\s\\S]*?)(?=\\n  [a-z][\\w-]*:\\n|$)`));
  assert.ok(match, `Missing job ${name}`);
  return match[1];
}

test('independent packaging selection is trusted combined-candidate-only; every main run builds fresh packages', async () => {
  const script = job('admission').match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const execute = new AsyncFunction('process', 'context', 'core', 'github', 'require', script);
  for (const kind of ['batch', 'singleton', 'main']) {
    for (const selected of [false, true]) {
      const inputs = kind === 'main' ? {} : { queue_ticket: 'ticket', queue_base: 'base',
        ...(kind === 'batch' ? { queue_batch: 'digest' } : {}) };
      const outputs = {};
      let comparisons = 0;
      class Api {
        async candidatePackaging(base, source) {
          assert.equal(base, 'base');
          assert.equal(source, 'source');
          comparisons++;
          return { build: selected, reason: 'tested' };
        }
      }
      await execute({ env: { QUEUE_MODE: 'enabled', QUEUE_PROFILE: 'batch-v1',
        DELIVERY_PROFILE: 'independent-v1', QUEUE_INPUTS: JSON.stringify(inputs), QUEUE_APP_ID: '42' } },
      { eventName: kind === 'main' ? 'push' : 'workflow_dispatch', ref: 'refs/heads/main', sha: 'source' },
      { setOutput: (key, value) => { outputs[key] = value; }, notice() {} }, {},
      name => name.endsWith('policy.cjs') ? { execution }
        : { admit: async () => 'source', admitBatchTip: async () => true, GitHubQueue: Api });
      assert.equal(outputs.packaging, String(kind === 'batch' ? selected : true));
      assert.equal(comparisons, kind === 'batch' ? 1 : 0);
    }
  }
  for (const value of ['future', 'independent-v1']) {
    await assert.rejects(execute({ env: { QUEUE_MODE: '', DELIVERY_PROFILE: value } }, {}, {}, {}, () => ({})));
  }
  const installer = job('installer');
  for (const step of ['Install .NET SDK', 'Restore locked installer dependencies',
    'Download exact Linux-published x64 application', 'Verify payload digests and build identity',
    'Build MSI and Burn bundle without installing'])
    assert.ok(installer.includes(`- name: ${step}\n        if: needs.version.outputs.packaging == 'true'`), step);
  const setup = job('installer-validation');
  for (const step of ['Install .NET SDK', 'Restore locked metadata and managed setup dependencies',
    'Compile managed setup without running integration tests', 'Test installer metadata contracts without installing']) {
    const body = setup.match(new RegExp(`      - name: ${step}\\n([\\s\\S]*?)(?=      - name:|$)`))[1];
    assert.doesNotMatch(body, /^        if:/m, `${step} is required even when MSI/Burn is not selected`);
  }
  assert.ok(setup.indexOf('- name: Restore locked metadata and managed setup dependencies')
    < setup.indexOf('- name: Test installer metadata contracts without installing'));
  assert.match(setup, /dotnet restore \.\\installer\\Kora\.Setup\\Kora\.Setup\.csproj --locked-mode/);
  assert.match(setup, /dotnet build installer\/Kora\.Setup\/Kora\.Setup\.csproj --configuration Release --no-restore/);
  assert.match(setup, /Test installer metadata contracts without installing\n        shell: pwsh/);
  assert.match(installer, /MSI\/Burn execution is not claimed/);
});

test('CI admission inline policy matches the deterministic ordinary and comparison routing contract', async () => {
  const script = job('admission').match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const execute = new AsyncFunction('process', 'context', 'core', 'github', 'require', script);
  for (const modeValue of ['', 'disabled', 'enabled', 'typo']) {
    for (const eventName of ['pull_request', 'push', 'workflow_dispatch']) {
      for (const ref of ['refs/heads/main', 'refs/heads/topic', 'refs/tags/v1.2.3']) {
        for (const inputs of [{}, { compare_portable_tests: true }, { compare_native_evidence: true }]) {
          const outputs = {};
          const operation = execute({ env: { QUEUE_MODE: modeValue, QUEUE_INPUTS: JSON.stringify(inputs) } },
            { eventName, ref, sha: 'a'.repeat(40) },
            { setOutput: (key, value) => { outputs[key] = value; }, notice() {} }, {}, name => {
              assert.equal(name, './eng/merge-queue/policy.cjs');
              return { execution };
            });
          if (modeValue === 'typo') { await assert.rejects(operation); continue; }
          await operation;
          const expected = execution({ modeValue, eventName, ref, sha: 'a'.repeat(40), inputs });
          assert.equal(outputs.full, String(expected.full), JSON.stringify({ modeValue, eventName, ref, inputs }));
          assert.equal(outputs.source, expected.source);
          assert.equal(outputs.candidate, 'false');
        }
      }
    }
  }
});

test('hourly CI coalesces automatic main pushes and runs only admitted changed hourly snapshots', async () => {
  const script = job('admission').match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const execute = new AsyncFunction('process', 'context', 'core', 'github', 'require', script);
  for (const mainBuildProfile of ['', 'hourly-v1']) {
    for (const eventName of ['push', 'schedule', 'workflow_dispatch', 'pull_request']) {
      for (const selected of [false, true]) {
        const outputs = {};
        let scheduled = 0;
        class Api {
          async load() { return { expected: true }; }
          async admitScheduledMain(state, attempt) {
            assert.equal(state.expected, true);
            assert.equal(attempt, 1);
            scheduled++;
            return selected;
          }
        }
        await execute({ env: { QUEUE_MODE: 'enabled', QUEUE_PROFILE: 'batch-v1',
          DELIVERY_PROFILE: 'independent-v1', MAIN_BUILD_PROFILE: mainBuildProfile,
          MAIN_RUN_ATTEMPT: '1',
          QUEUE_INPUTS: '{}', QUEUE_APP_ID: '42' } },
        { eventName, ref: 'refs/heads/main', sha: 'a'.repeat(40) },
        { setOutput: (key, value) => { outputs[key] = value; }, notice() {} }, {},
        name => name.endsWith('policy.cjs') ? { execution }
          : { admitBatchTip: async () => true, GitHubQueue: Api });
        const full = eventName !== 'pull_request' && (eventName === 'workflow_dispatch'
          || eventName === 'push' && !mainBuildProfile
          || eventName === 'schedule' && mainBuildProfile === 'hourly-v1' && selected);
        assert.equal(outputs.full, String(full), JSON.stringify({ mainBuildProfile, eventName, selected }));
        assert.equal(scheduled, eventName === 'schedule' && mainBuildProfile === 'hourly-v1' ? 1 : 0);
      }
    }
  }
  for (const values of [
    { MAIN_BUILD_PROFILE: 'future' },
    { MAIN_BUILD_PROFILE: 'hourly-v1', QUEUE_PROFILE: '' },
    { MAIN_BUILD_PROFILE: 'hourly-v1', DELIVERY_PROFILE: '' },
  ]) {
    await assert.rejects(execute({ env: { QUEUE_MODE: 'enabled', QUEUE_PROFILE: 'batch-v1',
      DELIVERY_PROFILE: 'independent-v1', QUEUE_INPUTS: '{}', ...values } }, {}, {}, {}, () => ({})));
  }
  assert.doesNotMatch(ci, /^  schedule:/m);
  assert.doesNotMatch(controller, /^  schedule:/m);
  assert.match(timer, /\n  schedule:\n    - cron: '2-57\/5 \* \* \* \*'/);
  assert.match(job('admission'), /permissions:\n      contents: read\n      actions: read/);
  assert.doesNotMatch(ci, /^      main_build_profile:/m);
  assert.match(controller, /MAIN_BUILD_PROFILE: \$\{\{ vars.KORA_MAIN_BUILD_PROFILE \}\}/);
});

test('candidate routing rejects disabled mode and delegates source identity to trusted admission', async () => {
  const script = job('admission').match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const execute = new AsyncFunction('process', 'context', 'core', 'github', 'require', script);
  await assert.rejects(execute({ env: { QUEUE_MODE: '', QUEUE_INPUTS: '{"queue_head":"x"}' } },
    {}, {}, {}, () => assert.fail()));
  const outputs = {};
  await execute({ env: { QUEUE_MODE: 'enabled', QUEUE_INPUTS: '{"queue_ticket":"ticket"}', QUEUE_APP_ID: '42' } },
    { eventName: 'workflow_dispatch', ref: 'refs/heads/main', sha: 'main' },
    { setOutput: (key, value) => { outputs[key] = value; } }, {},
    name => {
      if (name === './eng/merge-queue/policy.cjs') return { execution };
      assert.equal(name, './eng/merge-queue/github.cjs');
      return { admit: async ({ inputs }) => { assert.equal(inputs.app_id, '42'); return 'candidate'; } };
    });

  assert.equal(outputs.full, 'true');
  assert.equal(outputs.source, 'candidate');
  assert.equal(outputs.candidate, 'true');
  await assert.rejects(execute({ env: { QUEUE_MODE: 'enabled',
    QUEUE_INPUTS: '{"queue_ticket":"ticket","compare_portable_tests":true}' } },
    { eventName: 'workflow_dispatch', ref: 'refs/heads/main', sha: 'main' }, {}, {},
    () => ({ execution })), /timing comparison/);
});

test('batch workflow routing fails closed on unknown profiles and coalesces intermediate main/tag/manual work', async () => {
      const script = job('admission').match(/          script: \|\n([\s\S]*)/)[1]
        .split('\n').map(line => line.replace(/^            /, '')).join('\n');
      const execute = new AsyncFunction('process', 'context', 'core', 'github', 'require', script);
      for (const queueProfile of ['future', 'batch-v1']) {
        await assert.rejects(execute({ env: { QUEUE_MODE: '', QUEUE_PROFILE: queueProfile, QUEUE_INPUTS: '{}' } },
          {}, {}, {}, () => assert.fail()), /profile|requires enabled/);
      }
      for (const full of [false, true]) {
        for (const eventName of ['push', 'workflow_dispatch']) {
          for (const ref of ['refs/heads/main', 'refs/tags/v1.2.3']) {
            const outputs = {};
            await execute({ env: { QUEUE_MODE: 'enabled', QUEUE_PROFILE: 'batch-v1', QUEUE_INPUTS: '{}' } },
              { eventName, ref, sha: 'a'.repeat(40) }, { setOutput: (key, value) => { outputs[key] = value; }, notice() {} }, {},
              name => name.endsWith('policy.cjs') ? { execution } : { admitBatchTip: async () => full });
            assert.equal(outputs.full, String(full));
            assert.equal(outputs.candidate, 'false');
            assert.equal(outputs.source, 'a'.repeat(40));
          }
        }
      }
      assert.match(ci, /group: ci-.*github\.sha/);
      assert.match(job('release'), /group: release-\$\{\{ needs\.version\.outputs\.version \}\}/);
      assert.match(job('release-batch'), /group: \$\{\{ vars.KORA_MERGE_QUEUE_DELIVERY_PROFILE == 'independent-v1' && format\('release-source-\{0\}', github.sha\) \|\| 'merge-queue-controller' \}\}\n      cancel-in-progress: false\n      queue: max/);
      assert.match(controller, /queue: \$\{\{ vars\.KORA_MERGE_QUEUE_PROFILE == 'batch-v1' && 'max' \|\| 'single' \}\}/);
      const qualification = job('batch-tip-qualified');
      assert.match(qualification, /needs: \[admission, version, portable, windows-integration, installer, release, release-batch\]/);
      for (const result of ['ADMISSION', 'VERSION', 'PORTABLE', 'WINDOWS', 'INSTALLER', 'RELEASE'])
        assert.ok(qualification.includes(`test "$${result}" = success`));
      assert.match(qualification, /inputs\.queue_ticket == ''/);
      assert.match(job('version'), /already-published:.*KORA_MERGE_QUEUE_PROFILE == 'batch-v1' && 'false'/);
      assert.match(coverage, /startsWith\(github\.event\.workflow_run\.display_title, 'Merge queue PR #'\)/);
      assert.doesNotMatch(coverage, /startsWith\(github\.event\.workflow_run\.display_title, 'Merge queue batch/);
});

test('candidate jobs check out the admitted SHA, preserve all required identities and cannot publish', () => {
  assert.match(ci, /^run-name: "\$\{\{[^\n]*\}\}"$/m);
  for (const name of CHECKS.slice(0, 2)) assert.ok(ci.includes(`name: ${name}`));
  assert.ok(ci.includes('name: Validate installer packaging'));
  assert.match(job('version'), /needs: admission\n    if: needs\.admission\.outputs\.full == 'true'/);
  assert.match(job('version'), /ref: \$\{\{ needs\.admission\.outputs\.source \}\}/);
  assert.match(job('version'), /publish: \$\{\{ needs\.admission\.outputs\.candidate != 'true'/);
  assert.match(job('version'), /if: steps\.version\.outputs\.publish == 'true' && needs\.admission\.outputs\.candidate != 'true'/);
  for (const name of ['portable-tests', 'portable-policy', 'payload', 'windows-test-build', 'windows-test-partitions',
    'installer-validation', 'installer']) {
    assert.match(job(name), /ref: \$\{\{ needs\.version\.outputs\.source-revision \}\}/);
    assert.match(job(name), /persist-credentials: false/);
    assert.doesNotMatch(job(name), /permission[s]?:[\s\S]*write/);
  }
  for (const name of ['portable-tests', 'payload', 'installer']) {
    assert.match(job(name), /SOURCE_REVISION: \$\{\{ needs\.version\.outputs\.source-revision \}\}/);
    assert.doesNotMatch(job(name), /SourceRevision "\$env:GITHUB_SHA"|Revision "\$env:GITHUB_SHA"/);
  }
  assert.match(job('release'), /inputs\.queue_ticket == ''/);
  assert.match(job('windows-integration'), /needs: \[admission, version, windows-integration-shards\]/);
  assert.match(job('portable'), /needs: \[admission, version, portable-tests, portable-policy, payload\]/);
  assert.match(job('installer'), /needs: \[version, payload, installer-validation\]/);
  assert.match(job('payload'), /needs: version/);
  assert.doesNotMatch(job('payload'), /needs:.*portable/);
  assert.match(ci, /cancel-in-progress: \$\{\{ !inputs\.queue_ticket && vars\.KORA_MERGE_QUEUE_PROFILE != 'batch-v1' \}\}/);
});

test('independent producers are joined without preventing retirement of predecessor workflow runs', () => {
  const predecessorJobs = JOBS.map(name => ({ name, status: 'completed', conclusion: 'success' }));
  assert.equal(terminalJobs(predecessorJobs,
    workflowJobs('name: CI\n', '9f19d4298cde21e313481cec9042138d6378b7ba')), true);
  assert.equal(terminalJobs(predecessorJobs, workflowJobs(ci, 'current')), false);
  assert.ok(!JOBS.includes('Portable build, tests, and coverage'));
  assert.ok(!JOBS.includes('Publish and inspect exact-source payloads'));
  assert.match(job('portable-tests'), /name: Portable build, tests, and coverage/);
  assert.match(job('payload'), /name: Publish and inspect exact-source payloads/);
  assert.match(job('release'), /needs: \[version, portable, windows-integration, installer\]/);
  assert.match(job('portable'), /needs: \[admission, version, portable-tests, portable-policy, payload\]/);
});

test('trusted workflow schema keeps full main inventory and a separate unit-only candidate inventory', () => {
  const expected = workflowJobs(ci, 'current');
  assert.deepEqual(expected, PARALLEL_MAIN_JOBS);
  assert.deepEqual(workflowJobs(ci, 'current', true), PARALLEL_PR_JOBS);
  assert.equal(PARALLEL_PR_JOBS.length, 8);
  assert.equal(PARALLEL_MAIN_JOBS.length, 27);
  assert.ok(PARALLEL_PR_JOBS.every(name => PARALLEL_MAIN_JOBS.includes(name)));
  assert.ok(!PARALLEL_PR_JOBS.some(name => name.includes('Windows')));
  assert.deepEqual(workflowJobs('# merge-queue-job-schema: unit-pr-v1\n# merge-queue-delivery-schema: independent-v1\n',
    'historical', true), UNIT_PR_JOBS);
  const excluded = ['Compare portable test scheduling', 'Compare native fixture evidence',
    'Queue policy feedback', 'Publish GitHub release', 'Publish completed batch release', 'Qualify completed batch tip'];
  const actual = [...ci.matchAll(/^  ([a-z][\w-]*):\n    name: (.+)$/gm)].flatMap(([, id, name]) => {
    if (excluded.includes(name)) return [];
    if (!name.includes('${{')) return [name];
    const matrix = job(id).match(/^        (\w+): \[([^\]]+)\]$/m);
    assert.ok(matrix, `Missing bounded matrix for ${id}`);
    return matrix[2].split(',').map(value => name.replace(`\${{ matrix.${matrix[1]} }}`, value.trim()));
  });
  assert.deepEqual(actual.sort(), [...expected].sort());
  assert.equal(new Set(actual).size, actual.length);
  for (const [blob, inventory] of Object.entries(PREDECESSOR_WORKFLOWS))
    assert.equal(workflowJobs('name: CI\n', blob), inventory);
  for (const source of ['name: CI\n', '# merge-queue-job-schema: unknown\n',
    '# merge-queue-job-schema: windows-12-v1\n# merge-queue-job-schema: windows-12-v1\n',
    '# merge-queue-job-schema: \n',
    '# merge-queue-job-schema: windows-12-v1\n# merge-queue-delivery-schema: future\n',
    '# merge-queue-job-schema: windows-12-v1\n# merge-queue-delivery-schema: independent-v1\n# merge-queue-delivery-schema: independent-v1\n']) {
    const inventory = workflowJobs(source, 'unknown');
    assert.equal(inventory, null);
    assert.equal(terminalJobs(actual.map(name => ({ name, status: 'completed', conclusion: 'success' })), inventory), false);
    assert.equal(requiredJobsState([], inventory), 'pending');
  }
  assert.equal(workflowJobs('name: CI\n', '__proto__'), null);
  assert.deepEqual(workflowJobs('# merge-queue-job-schema: windows-12-v1\r\n', 'unknown'), WINDOWS_12_JOBS);
});

test('Windows tests scale out to twelve artifact-only jobs behind predecessor-compatible gates', () => {
  const producer = job('windows-test-build');
  const consumers = job('windows-test-partitions');
  assert.match(producer, /runs-on: windows-latest/);
  assert.equal((producer.match(/dotnet build tests\/Kora.Windows.IntegrationTests/g) || []).length, 1);
  assert.match(producer, /Publish-WindowsTestArtifact\.ps1 -SourceRevision '\$\{\{ needs\.version\.outputs\.source-revision \}\}'/);
  assert.match(consumers, /needs: \[version, windows-test-build\]/);
  assert.match(consumers, /fail-fast: false/);
  const partitions = consumers.match(/partition: \[([^\]]+)\]/)[1].split(',').map(value => value.trim());
  assert.equal(partitions.length, 12);
  assert.equal(new Set(partitions).size, 12);
  assert.doesNotMatch(consumers, /dotnet (restore|build)|--project|max-threads|larger|xlarge/);
  assert.match(consumers, /-Partition '\$\{\{ matrix\.partition \}\}' -TestModuleDirectory/);
  assert.match(consumers, /-ExpectedSourceRevision '\$\{\{ needs\.version\.outputs\.source-revision \}\}'/);
  assert.match(consumers, /KORA_TEST_NATIVE_EVIDENCE_MODE: buffered\r?\n/);
  assert.match(consumers, /windows-test-build-\$\{\{ needs\.version\.outputs\.source-revision \}\}/);
  assert.match(consumers, /windows-execution-results-\$\{\{ matrix\.partition \}\}/);
  assert.match(job('windows-integration-shards'), /needs: \[admission, version, windows-test-build, windows-test-partitions\]/);
  assert.ok(!JOBS.includes('Build exact-source Windows test modules'));
  for (const partition of partitions) assert.ok(!JOBS.includes(`Windows test partition (${partition})`));
  assert.match(job('windows-integration'), /Test-WindowsIntegrationScheduling\.ps1 -RetainedResultsDirectory/);
  assert.match(job('windows-integration'), /-ExpectedCatalogPath.*-ExpectedSourceRevision/);
});

test('legacy Windows job identities fail closed unless the shared build and all twelve jobs succeed', () => {
  const source = job('windows-integration-shards');
  const guard = source.match(/        run: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^          /, '')).join('\n');
  assert.match(guard, /if \(\$env:BUILD_RESULT -cne 'success' -or \$env:PARTITION_RESULT -cne 'success'\)/);
  assert.match(guard, /throw "Windows execution is incomplete/);
  assert.match(source, /if: always\(\)/);
});

test('required aggregate skips only an explicitly waiting admission or an already-published release', () => {
  for (const name of ['portable', 'windows-integration']) {
    const expression = job(name).match(/^    if: (.+)$/m)[1]
      .replace('always()', 'true')
      .replaceAll('needs.version.outputs.already-published', "needs.version.outputs['already-published']");
    const evaluate = new Function('needs', 'github', `return ${expression};`);
    for (const result of ['success', 'failure', 'cancelled', 'skipped']) {
      for (const full of ['true', 'false', '']) {
        for (const versionResult of ['success', 'failure', 'cancelled', 'skipped']) {
          const needs = { admission: { result, outputs: { full, candidate: 'false' } },
            version: { result: versionResult, outputs: {} } };
          assert.equal(evaluate(needs, { event_name: 'push' }), !(result === 'success' && full === 'false'),
            JSON.stringify(needs));
          needs.version.outputs['already-published'] = 'true';
          assert.equal(evaluate(needs, { event_name: 'push' }), false);
        }
      }
    }
  }
});

test('all Windows integration producers and aggregates are post-merge only, including fail-closed missing candidate flags', () => {
  for (const name of ['windows-test-build', 'windows-test-partitions', 'windows-integration-shards', 'windows-integration']) {
    const expression = job(name).match(/^    if: (.+)$/m)[1]
      .replace('always()', 'true')
      .replaceAll('needs.version.outputs.preflight-source', "needs.version.outputs['preflight-source']")
      .replaceAll('needs.version.outputs.source-revision', "needs.version.outputs['source-revision']")
      .replaceAll('needs.version.outputs.already-published', "needs.version.outputs['already-published']");
    const evaluate = new Function('needs', 'github', `return ${expression};`);
    for (const event_name of ['pull_request', 'push', 'workflow_dispatch']) {
      for (const candidate of ['true', 'false', '', undefined, 'unknown']) {
        const needs = { admission: { result: 'success', outputs: { full: 'true', candidate } },
          version: { outputs: { candidate, 'preflight-source': 'source', 'source-revision': 'source' } } };
        assert.equal(evaluate(needs, { event_name }), event_name !== 'pull_request' && candidate === 'false',
          JSON.stringify({ name, event_name, candidate }));
        needs.version.outputs['already-published'] = 'true';
        assert.equal(evaluate(needs, { event_name }), false);
      }
    }
  }
});

test('portable aggregate requires tests, policy and payload producers and fails closed for incomplete outcomes', () => {
  const source = job('portable');
  assert.match(source, /TEST_RESULT: \$\{\{ needs\.portable-tests\.result \}\}/);
  assert.match(source, /POLICY_RESULT: \$\{\{ needs\.portable-policy\.result \}\}/);
  assert.match(source, /PAYLOAD_RESULT: \$\{\{ needs\.payload\.result \}\}/);
  const script = source.match(/        run: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^          /, '')).join('\n');
  const { spawnSync } = require('node:child_process');
  const outcomes = ['success', 'failure', 'cancelled', 'skipped', '', 'unknown', 'SUCCESS'];
  const values = outcomes.map(value => `'${value}'`).join(',');
  const checks = `foreach ($tests in @(${values})) { foreach ($policy in @(${values})) { foreach ($payload in @(${values})) {
    $env:TEST_RESULT = $tests; $env:POLICY_RESULT = $policy; $env:PAYLOAD_RESULT = $payload;
    $failed = $false; try { & { ${script} } } catch { $failed = $true };
    if ($failed -ne ($tests -cne 'success' -or $policy -cne 'success' -or $payload -cne 'success')) {
      throw 'Incorrect aggregate outcome.'
    }
  } } }`;
  const result = spawnSync('pwsh', ['-NoProfile', '-NonInteractive', '-Command', checks], { encoding: 'utf8' });
  assert.equal(result.error, undefined);
  assert.equal(result.status, 0, result.stderr || result.stdout);
});

test('independent policy and setup proof start after preflight, without unit or payload dependencies', () => {
  for (const name of ['portable-policy', 'installer-validation']) {
    const source = job(name);
    assert.match(source, /^    needs: version$/m);
    assert.doesNotMatch(source, /^    needs:.*(?:payload|portable-tests)/m);
    assert.doesNotMatch(source, /continue-on-error|permissions:|GH_TOKEN|contents: write/);
    assert.match(source, /needs\.version\.outputs\.preflight-source != '' && needs\.version\.outputs\.preflight-source == needs\.version\.outputs\.source-revision/);
  }
  for (const command of ['Test-BuildVersion.ps1', 'Test-GitHubRelease.ps1', 'Test-Run.ps1',
    'Test-CodeCoverage.ps1', 'Test-Architecture.ps1', 'release-comments.test.cjs']) {
    assert.ok(job('portable-policy').includes(command), command);
    assert.ok(!job('portable-tests').includes(command), command);
  }
  const installer = job('installer');
  assert.match(installer, /needs: \[version, payload, installer-validation\]/);
  assert.doesNotMatch(installer, /^    if:.*(?:always|failure|cancelled)\(/m);
  const dependencies = installer.match(/^    needs: \[([^\]]+)\]$/m)[1].split(',').map(value => value.trim());
  const condition = installer.match(/^    if: (.+)$/m)[1]
    .replaceAll('needs.version.outputs.preflight-source', "needs.version.outputs['preflight-source']")
    .replaceAll('needs.version.outputs.source-revision', "needs.version.outputs['source-revision']");
  const evaluate = new Function('needs', `return ${condition};`);
  const packaging = installer.match(/- name: Build MSI and Burn bundle without installing\n        if: (.+)\n/)[1];
  const buildSelected = new Function('needs', `return ${packaging};`);
  for (const selected of [false, true]) {
    for (const payload of ['success', 'failure', 'cancelled', 'skipped', '', 'unknown']) {
      for (const setup of ['success', 'failure', 'cancelled', 'skipped', '', 'unknown']) {
        const needs = { version: { result: 'success', outputs: {
          'preflight-source': 'source', 'source-revision': 'source', packaging: String(selected) } },
        payload: { result: payload }, 'installer-validation': { result: setup } };
        const starts = dependencies.every(name => needs[name].result === 'success') && evaluate(needs);
        assert.equal(starts, payload === 'success' && setup === 'success');
        assert.equal(starts && buildSelected(needs), selected && payload === 'success' && setup === 'success');
      }
    }
  }
});

test('controller wakes on both priority label additions and removals without trusting event labels', () => {
  const events = controller.match(/pull_request_target:\n    branches: \[main\]\n    types: \[([^\]]+)\]/);
  assert.ok(events);
  const types = events[1].split(',').map(value => value.trim());
  assert.ok(types.includes('labeled'));
  assert.ok(types.includes('unlabeled'));
  assert.doesNotMatch(controller, /github\.event\.label|context\.payload\.label/);
});

test('merge and CI events wake the serialized trusted controller without waiting for the recovery timer', () => {
  assert.match(controller, /pull_request_target:\n    branches: \[main\]\n    types: \[[^\]]*\bclosed\b[^\]]*\]/);
  assert.match(controller, /\n  push:\n    branches: \[main\]/);
  assert.match(controller, /\n  workflow_run:\n    workflows: \[CI\]\n    branches: \[main\]\n    types: \[requested, completed\]/);
  assert.doesNotMatch(controller, /^  schedule:/m);
  assert.match(timer, /\n  schedule:\n    - cron: '2-57\/5 \* \* \* \*'/);
  assert.match(controller, /\n  workflow_dispatch:/);
  assert.match(controller, /concurrency:\n  group: merge-queue-controller\n  cancel-in-progress: false/);
});

test('waiting PR feedback cannot occupy a controller runner; candidate and main lifecycle events remain wakeups', () => {
  const expression = controller.match(/^    if: (.+)$/m)[1];
  const enabled = new Function('vars', 'github', `return ${expression};`);
  for (const mode of ['enabled', '', 'disabled', 'future']) {
    for (const event of ['pull_request_target', 'push', 'workflow_dispatch', 'workflow_run']) {
      for (const runEvent of ['pull_request', 'workflow_dispatch', 'push', 'schedule']) {
        assert.equal(enabled({ KORA_MERGE_QUEUE_MODE: mode },
          { event_name: event, event: { workflow_run: { event: runEvent } } }),
        mode === 'enabled' && !(event === 'workflow_run' && runEvent === 'pull_request'),
        JSON.stringify({ mode, event, runEvent }));
      }
    }
  }
  assert.equal(enabled({ KORA_MERGE_QUEUE_MODE: 'enabled' },
    { event_name: 'workflow_dispatch', event: {} }), true);
  assert.match(controller, /types: \[requested, completed\]/);
  assert.match(controller, /workflow_run:\n    workflows: \[CI\]\n    branches: \[main\]/);
  assert.match(controller, /types: \[[^\]]*\bsynchronize\b[^\]]*\bauto_merge_enabled\b[^\]]*\bauto_merge_disabled\b[^\]]*\]/);
});

test('independent timer only requests protected reconciliation with a minimal Actions token', async () => {
  assert.match(timer, /permissions: \{\}/);
  assert.match(timer, /push:\n    branches: \[main\]\n    paths: \[\.github\/workflows\/merge-queue-timer.yml\]/);
  assert.match(timer, /concurrency:\n  group: merge-queue-timer\n  cancel-in-progress: false/);
  assert.match(timer, /timeout-minutes: 2\n    permissions:\n      actions: write/);
  assert.match(timer, /^    if: vars.KORA_MERGE_QUEUE_MODE == 'enabled'$/m);
  assert.doesNotMatch(timer, /pull_request|workflow_run|workflow_dispatch:\n|actions\/checkout|secrets\.|environment:|contents: write|checks: write|administration:|queue_ticket|queue\.json/);
  const script = timer.match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const execute = new AsyncFunction('github', 'context', 'core', script);
  for (const failure of [null, 403, 503]) {
    const calls = [];
    const messages = [];
    const operation = execute({ rest: { actions: {
      async createWorkflowDispatch(parameters) {
        calls.push(parameters);
        if (failure) throw Object.assign(new Error('Dispatch denied'), { status: failure });
      },
    } } }, { repo: { owner: 'owner', repo: 'repo' } }, { notice: message => messages.push(message) });
    if (failure) await assert.rejects(operation, /Dispatch denied/);
    else await operation;
    assert.deepEqual(calls, [{ owner: 'owner', repo: 'repo', workflow_id: 'merge-queue.yml',
      ref: 'main', inputs: { operation: 'reconcile' } }]);
    assert.equal(messages.length, failure ? 0 : 1);
  }
});

test('deferred wake waits in its own environment, then only requests protected reconciliation', async () => {
  assert.match(deferredWake, /^on:\n  workflow_dispatch:\n\npermissions: \{\}\n/m);
  assert.match(deferredWake, /concurrency:\n  group: merge-queue-deferred-wake\n  cancel-in-progress: false/);
  assert.match(deferredWake, /^    if: vars.KORA_MERGE_QUEUE_MODE == 'enabled' && github.ref == 'refs\/heads\/main'$/m);
  assert.match(deferredWake, /timeout-minutes: 2\n    environment: merge-queue-deferred-wake\n    permissions:\n      actions: write\n    steps:/);
  assert.doesNotMatch(deferredWake, /schedule:|push:|pull_request|workflow_run|workflow_dispatch:\n    inputs|actions\/checkout|secrets\.|contents: write|checks: write|administration:|queue_ticket|queue\.json|ci\.yml/);
  const script = deferredWake.match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const created = Date.parse('2026-12-03T00:00:00Z');
  const realNow = Date.now;
  try {
    for (const [elapsed, dispatched] of [[0, false], [59 * 60_000 - 1, false], [59 * 60_000, true], [61 * 60_000, true]]) {
      for (const failure of dispatched ? [null, 403] : [null]) {
        const calls = [];
        const messages = [];
        Date.now = () => created + elapsed;
        const execute = new AsyncFunction('github', 'context', 'core', script);
        const operation = execute({ rest: { actions: {
          async getWorkflowRun(parameters) {
            calls.push(['run', parameters]);
            return { data: { created_at: '2026-12-03T00:00:00Z' } };
          },
          async createWorkflowDispatch(parameters) {
            calls.push(['dispatch', parameters]);
            if (failure) throw Object.assign(new Error('Dispatch denied'), { status: failure });
          },
        } } }, { repo: { owner: 'owner', repo: 'repo' }, runId: 7 }, { notice: message => messages.push(message) });
        if (!dispatched) await assert.rejects(operation, /before its sixty-minute environment wait timer/);
        else if (failure) await assert.rejects(operation, /Dispatch denied/);
        else await operation;
        assert.deepEqual(calls[0], ['run', { owner: 'owner', repo: 'repo', run_id: 7 }]);
        assert.deepEqual(calls.slice(1), dispatched ? [['dispatch', { owner: 'owner', repo: 'repo',
          workflow_id: 'merge-queue.yml', ref: 'main', inputs: { operation: 'reconcile' } }]] : []);
        assert.equal(messages.length, dispatched && !failure ? 1 : 0);
      }
    }
  } finally {
    Date.now = realNow;
  }
});

test('controller workflow awaits its summary on success and preserves reconciliation failures', async () => {
  const script = controller.match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const execute = new AsyncFunction('process', 'context', 'core', 'github', 'require', script);
  for (const outcome of ['idle', 'validating', 'dispatched', 'merged', 'failed']) {
    const calls = [];
    const failure = new Error('Synthetic reconciliation failure');
    const api = { summarize: async result => {
      await Promise.resolve();
      calls.push(['summary', result]);
    } };
    const operation = execute({ env: { QUEUE_APP_ID: '42' } }, {}, {
      notice: message => calls.push(['notice', message]),
    }, {}, name => {
      if (name === './eng/merge-queue/github.cjs') return { GitHubQueue: class {
        constructor(github, context, core, appId) { assert.equal(appId, '42'); return api; }
      } };
      if (name === './eng/merge-queue/policy.cjs') return { controllerOperation };
      assert.equal(name, './eng/merge-queue/controller.cjs');
      return { reconcile: async value => {
        assert.equal(value, api);
        if (outcome === 'failed') throw failure;
        return outcome;
      } };
    });
    if (outcome === 'failed') await assert.rejects(operation, error => error === failure);
    else await operation;
    assert.deepEqual(calls, outcome === 'failed' ? [['summary', 'failed']]
      : [['notice', `Merge queue: ${outcome}.`], ['summary', outcome]]);
  }
});

test('manual recovery uses the same trusted main checkout, App environment and serialized lane with explicit inputs', async () => {
  assert.match(controller, /options: \[reconcile, recover-unobservable-dispatch, migrate-batch-v1, rollback-batch-v1, repair-batch, resume-batch, repair-controller, repair-completed-tip, hold-independent-delivery, prepare-independent-delivery, resume-independent-delivery, abort-independent-delivery, hold-main-builds, prepare-main-builds, resume-main-builds, abort-main-builds\]/);
  assert.match(controller, /acknowledge_uncertain_dispatch:[\s\S]*?type: boolean\n        default: false/);
  assert.match(controller, /ref: refs\/heads\/main\n          persist-credentials: false/);
  assert.match(controller, /environment: merge-queue/);
  assert.match(controller, /concurrency:\n  group: merge-queue-controller\n  cancel-in-progress: false/);
  assert.match(controller, /QUEUE_INPUTS: \$\{\{ toJSON\(inputs\) \}\}/);
  assert.match(controller, /QUEUE_RUN_ATTEMPT: \$\{\{ github.run_attempt \}\}/);
  const script = controller.match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const execute = new AsyncFunction('process', 'context', 'core', 'github', 'require', script);
  for (const scenario of ['recovered', 'failed', 'mixed', 'unknown']) {
    const calls = [];
    const context = { eventName: 'workflow_dispatch', ref: 'refs/heads/main', runId: 123, actor: 'operator' };
    const inputs = { operation: 'recover-unobservable-dispatch', recovery_checkpoint: 'a'.repeat(40),
      recovery_ticket: '01234567-89ab-cdef-0123-456789abcdef', acknowledge_uncertain_dispatch: true };
    if (scenario === 'mixed') inputs.operation = 'reconcile';
    if (scenario === 'unknown') inputs.operation = 'unknown';
    const api = { summarize: async outcome => calls.push(['summary', outcome]) };
    const operation = execute({ env: { QUEUE_APP_ID: '42', QUEUE_INPUTS: JSON.stringify(inputs), QUEUE_RUN_ATTEMPT: '1' } },
      context, { notice: message => calls.push(['notice', message]) }, {}, name => {
        if (name === './eng/merge-queue/github.cjs') return { GitHubQueue: class { constructor() { return api; } } };
        if (name === './eng/merge-queue/policy.cjs') return { controllerOperation };
        if (name === './eng/merge-queue/controller.cjs') return { reconcile: async () => assert.fail('Recovery must not select a candidate.') };
        assert.equal(name, './eng/merge-queue/recovery.cjs');
        return { recover: async (received, options) => {
          assert.equal(received, api);
          assert.deepEqual(options, { context, inputs, attempt: 1 });
          calls.push(['recover']);
          if (scenario === 'failed') throw new Error('Recovery denied');
          return 'recovered';
        } };
      });
    if (scenario === 'recovered') {
      await operation;
      assert.deepEqual(calls, [['recover'], ['notice', 'Merge queue: recovered.'], ['summary', 'recovered']]);
    } else {
      await assert.rejects(operation, /Recovery|Unknown/);
      assert.deepEqual(calls.at(-1), ['summary', 'failed']);
    }
  }
});

test('main scheduling administrator operations use the existing protected serialized controller without variable permissions', async () => {
  const script = controller.match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const execute = new AsyncFunction('process', 'context', 'core', 'github', 'require', script);
  for (const operation of ['hold-main-builds', 'prepare-main-builds', 'resume-main-builds', 'abort-main-builds']) {
    let invoked = false;
    const api = { summarize: async () => {} };
    const inputs = { operation, main_build_profile: 'hourly-v1', acknowledge_batch_change: true,
      recovery_checkpoint: 'a'.repeat(40) };
    const context = { eventName: 'workflow_dispatch', ref: 'refs/heads/main', actor: 'operator', runId: 123 };
    await execute({ env: { QUEUE_APP_ID: '42', QUEUE_PROFILE: 'batch-v1',
      DELIVERY_PROFILE: 'independent-v1', MAIN_BUILD_PROFILE: 'hourly-v1',
      QUEUE_INPUTS: JSON.stringify(inputs), QUEUE_RUN_ATTEMPT: '1' } }, context, { notice() {} }, {},
    name => {
      if (name.endsWith('github.cjs')) return { GitHubQueue: class { constructor(...args) {
        assert.equal(args[5], 'hourly-v1'); return api;
      } } };
      if (name.endsWith('policy.cjs')) return { controllerOperation };
      if (name.endsWith('controller.cjs')) return { reconcile: () => assert.fail('Administrator operations cannot reserve candidates.') };
      assert.equal(name, './eng/merge-queue/recovery.cjs');
      return { changeMainBuildState: async (actual, value) => {
        invoked = true;
        assert.equal(actual, api);
        assert.equal(value.context, context);
        assert.deepEqual(value.inputs, inputs);
        assert.equal(value.attempt, 1);
        assert.equal(value.profile, 'batch-v1');
        return 'main-builds-ready';
      } };
    });
    assert.equal(invoked, true);
  }
  assert.doesNotMatch(controller, /permission-administration: write|variables: write|updateRepoVariable|deleteRepoVariable/);
});

test('guarded delivery operations use the existing protected serialized administrator route without configuration permissions', async () => {
  const script = controller.match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
  const execute = new AsyncFunction('process', 'context', 'core', 'github', 'require', script);
  const { controllerOperation } = require('./policy.cjs');
  for (const operation of ['hold', 'prepare', 'resume', 'abort'].map(name => `${name}-independent-delivery`)) {
    const calls = [];
    const inputs = { operation, recovery_checkpoint: 'a'.repeat(40), acknowledge_batch_change: true };
    const context = { eventName: 'workflow_dispatch', ref: 'refs/heads/main', actor: 'operator', runId: 123 };
    const api = { summarize: async value => calls.push(['summary', value]) };
    await execute({ env: { QUEUE_APP_ID: '42', QUEUE_INPUTS: JSON.stringify(inputs), QUEUE_RUN_ATTEMPT: '1',
      QUEUE_PROFILE: 'batch-v1' } },
      context, { notice: message => calls.push(['notice', message]) }, {}, name => {
        if (name === './eng/merge-queue/policy.cjs') return { controllerOperation };
        if (name === './eng/merge-queue/controller.cjs') return { reconcile: () => assert.fail() };
        if (name === './eng/merge-queue/github.cjs') return { GitHubQueue: class { constructor() { return api; } } };
        assert.equal(name, './eng/merge-queue/recovery.cjs');
        return { changeDeliveryState: async (received, options) => {
          assert.equal(received, api);
          assert.deepEqual(options, { context, inputs, attempt: 1, profile: 'batch-v1' });
          calls.push(['transition', operation]);
          return operation;
        } };
      });
    assert.deepEqual(calls, [['transition', operation], ['notice', `Merge queue: ${operation}.`], ['summary', operation]]);
  }
  assert.doesNotMatch(controller, /permission-variables|permission-administration: write|updateRepoVariable|createRepoVariable/);
});

test('privileged controller never checks out PR code, bypasses protection or waits for CI on a runner', () => {
  assert.match(controller, /environment: merge-queue/);
  assert.match(controller, /ref: refs\/heads\/main/);
  assert.match(controller, /persist-credentials: false/);
  assert.match(controller, /cancel-in-progress: false/);
  assert.match(controller, /permission-administration: read/);
  assert.doesNotMatch(controller, /permission-administration: write|persist-credentials: true|pull_request\.head|sleep|while \(/);
  assert.match(controller, /if: vars\.KORA_MERGE_QUEUE_MODE == 'enabled'/);
  assert.ok(GATE);
  for (const uses of (ci + controller + timer + deferredWake).matchAll(/uses: ([^\s]+)/g)) {
    assert.match(uses[1], /^[^@]+@[0-9a-f]{40}$/);
  }
  new vm.Script(`(async () => { ${controller.match(/          script: \|\n([\s\S]*)/)[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n')} })`);
});

function coverageScript(name) {
  const match = coverage.match(new RegExp(`      - name: ${name}\\n[\\s\\S]*?          script: \\|\\n([\\s\\S]*?)(?=\\n      - name: |$)`));
  assert.ok(match, `Missing coverage script ${name}`);
  return match[1]
    .split('\n').map(line => line.replace(/^            /, '')).join('\n');
}

function coverageFixture(overrides = {}) {
  const script = coverageScript('Resolve validated coverage destination');
  const execute = new AsyncFunction('process', 'context', 'core', 'github', script);
  const outputs = {};
  const calls = [];
  const ticket = '01234567-89ab-cdef-0123-456789abcdef';
  const run = { event: 'workflow_dispatch', display_title: `Merge queue PR #17 [${ticket}]`,
    head_branch: 'main', ...overrides };
  const github = {
    rest: {
      pulls: { get: async args => { calls.push(['pull', args]); return { data: { head: { sha: 'current-head' } } }; } },
      checks: { listForRef: 'listChecks' },
    },
    paginate: async (method, args, transform) => {
      assert.equal(method, 'listChecks');
      calls.push(['checks', args]);
      const data = [{ app: { id: 42 }, external_id: ticket }];
      return transform ? transform({ data }) : data;
    },
  };
  return { outputs, calls, github, run, execute: () => execute({ env: { QUEUE_APP_ID: '42' } },
    { repo: { owner: 'owner', repo: 'repo' }, payload: { workflow_run: run } },
    { setOutput: (key, value) => { outputs[key] = value; }, notice: message => calls.push(['notice', message]) }, github) };
}

test('ordinary PR coverage keeps its associated destination and rejects missing PR identity', async () => {
  const value = coverageFixture({ event: 'pull_request', pull_requests: [{ number: 12 }] });
  await value.execute();
  assert.equal(value.outputs.number, 12);
  assert.deepEqual(value.calls, []);
  await assert.rejects(coverageFixture({ event: 'pull_request', pull_requests: [] }).execute(), /no valid associated pull request/);
});

test('candidate coverage requires the queue App ticket on the current head', async () => {
  const value = coverageFixture();
  await value.execute();
  assert.equal(value.outputs.number, 17);
  assert.equal(value.calls[0][1].pull_number, 17);
  assert.equal(value.calls[1][1].ref, 'current-head');
  assert.equal(value.calls[1][1].check_name, GATE);
  assert.equal(value.calls[1][1].per_page, 100);
});

test('stale-head, unrelated ticket and wrong-App coverage is not posted as current evidence', async () => {
  for (const checks of [[], [{ app: { id: 42 }, external_id: 'other-ticket' }],
    [{ app: { id: 7 }, external_id: '01234567-89ab-cdef-0123-456789abcdef' }]]) {
    const value = coverageFixture();
    value.github.paginate = async () => checks;
    await value.execute();
    assert.equal(value.outputs.number, undefined);
    assert.equal(value.calls.at(-1)[0], 'notice');
  }
  assert.equal((coverage.match(/if: steps\.producer\.outputs\.ready == 'true' && steps\.destination\.outputs\.number != ''/g) || []).length, 2);
});

test('malformed candidate coverage titles and untrusted workflow branches fail explicitly', async () => {
  for (const overrides of [{ display_title: 'Merge queue PR #17 [not-a-ticket]' },
    { display_title: 'Merge queue PR #0 [01234567-89ab-cdef-0123-456789abcdef]' },
    { head_branch: 'topic' },
    { display_title: 'Merge queue PR #9007199254740992 [01234567-89ab-cdef-0123-456789abcdef]' }]) {
    const value = coverageFixture(overrides);
    await assert.rejects(value.execute(), /Invalid candidate coverage/);
    assert.equal(value.outputs.number, undefined);
    assert.deepEqual(value.calls, []);
  }
});

function coverageProducerFixture({ event = 'pull_request', jobs = [
  { name: CHECKS[0], status: 'completed', conclusion: 'success' },
] } = {}) {
  const execute = new AsyncFunction('context', 'core', 'github', coverageScript('Verify coverage producer'));
  const outputs = {};
  const notices = [];
  const calls = [];
  const github = {
    rest: { actions: { listJobsForWorkflowRun: 'listJobs' } },
    paginate: async (method, args) => {
      calls.push({ method, args });
      return jobs;
    },
  };
  return { outputs, notices, calls, github, execute: () => execute(
    { repo: { owner: 'owner', repo: 'repo' }, payload: { workflow_run: { id: 123, event } } },
    { setOutput: (key, value) => { outputs[key] = value; }, notice: message => notices.push(message) }, github) };
}

test('ordinary and candidate coverage requires a successful portable producer from the latest run attempt', async () => {
  for (const event of ['pull_request', 'workflow_dispatch']) {
    const value = coverageProducerFixture({ event });
    await value.execute();
    assert.equal(value.outputs.ready, 'true');
    assert.deepEqual(value.notices, []);
    assert.deepEqual(value.calls, [{ method: 'listJobs', args: {
      owner: 'owner', repo: 'repo', run_id: 123, filter: 'latest', per_page: 100,
    } }]);
  }
});

test('policy-only PR coverage skips reporting with an explicit notice and no ready output', async () => {
  const value = coverageProducerFixture({ jobs: [
    { name: CHECKS[0], status: 'completed', conclusion: 'skipped' },
    { name: 'Queue policy feedback', status: 'completed', conclusion: 'success' },
  ] });
  await value.execute();
  assert.deepEqual(value.outputs, {});
  assert.equal(value.notices.length, 1);
  assert.match(value.notices[0], /policy-only.*coverage was not produced/i);
});

test('missing, duplicate and unfinished coverage producers fail instead of silently skipping', async () => {
  const producer = { name: CHECKS[0], status: 'completed', conclusion: 'success' };
  for (const jobs of [[], [{ ...producer, name: 'Other job' }], [producer, producer],
    [{ ...producer, status: 'in_progress' }]]) {
    const value = coverageProducerFixture({ jobs });
    await assert.rejects(value.execute(), /exactly one completed portable build job/);
    assert.deepEqual(value.outputs, {});
    assert.deepEqual(value.notices, []);
  }
});

test('unsuccessful portable producers cannot publish coverage for ordinary or candidate runs', async () => {
  for (const event of ['pull_request', 'workflow_dispatch']) {
    for (const conclusion of ['skipped', 'failure', 'cancelled', 'neutral', null]) {
      const value = coverageProducerFixture({ event, jobs: [
        { name: CHECKS[0], status: 'completed', conclusion },
      ] });
      await assert.rejects(value.execute(), /portable build did not succeed/);
      assert.deepEqual(value.outputs, {});
      assert.deepEqual(value.notices, []);
    }
  }
});

test('only successful policy feedback can justify a skipped PR producer, never a candidate producer', async () => {
  const producer = { name: CHECKS[0], status: 'completed', conclusion: 'skipped' };
  const feedback = { name: 'Queue policy feedback', status: 'completed', conclusion: 'success' };
  for (const jobs of [[producer, { ...feedback, conclusion: 'failure' }],
    [producer, { ...feedback, conclusion: 'skipped' }],
    [producer, { ...feedback, status: 'in_progress' }], [producer, feedback, feedback]]) {
    const value = coverageProducerFixture({ jobs });
    await assert.rejects(value.execute(), /portable build did not succeed/);
    assert.deepEqual(value.outputs, {});
    assert.deepEqual(value.notices, []);
  }
  const candidate = coverageProducerFixture({ event: 'workflow_dispatch', jobs: [producer, feedback] });
  await assert.rejects(candidate.execute(), /portable build did not succeed/);
  assert.deepEqual(candidate.outputs, {});
  assert.deepEqual(candidate.notices, []);
});

test('coverage job lookup failures remain explicit and cannot authorize reporting', async () => {
  const value = coverageProducerFixture();
  value.github.paginate = async () => { throw new Error('Job lookup unavailable'); };
  await assert.rejects(value.execute(), /Job lookup unavailable/);
  assert.deepEqual(value.outputs, {});
  assert.deepEqual(value.notices, []);
});

function coverageRouteFixture({ run = {}, jobs, checks, lookupFailure, artifactFailure, reportFailure, comments = [] } = {}) {
  const destination = coverageFixture({ id: 123, event: 'pull_request', pull_requests: [{ number: 12 }], ...run });
  const producer = coverageProducerFixture({ event: destination.run.event, jobs });
  if (checks) destination.github.paginate = async () => checks;
  if (lookupFailure) producer.github.paginate = async () => { throw lookupFailure; };
  const effects = [];
  return { destination, producer, effects, execute: async () => {
    for (const match of coverage.matchAll(/      - name: ([^\n]+)\n([\s\S]*?)(?=\n      - name: |$)/g)) {
      const [, name, body] = match;
      const condition = body.match(/^        if: (.+)$/m)?.[1];
      const steps = { producer: { outputs: { ready: '', ...producer.outputs } },
        destination: { outputs: { number: '', ...destination.outputs } } };
      if (condition && !new Function('steps', `return ${condition};`)(steps)) continue;
      if (name === 'Verify coverage producer') await producer.execute();
      else if (name === 'Resolve validated coverage destination') await destination.execute();
      else if (name === 'Download coverage report') {
        effects.push('artifact');
        if (artifactFailure) throw artifactFailure;
      }
      else if (name === 'Post or update coverage comment') {
        const publish = new AsyncFunction('require', 'context', 'github',
          coverageScript(name).replace('${{ steps.destination.outputs.number }}', String(destination.outputs.number)));
        await publish(name => {
          assert.equal(name, 'fs');
          return { readFileSync: () => {
            effects.push('report');
            if (reportFailure) throw reportFailure;
            return 'coverage summary';
          } };
        }, { repo: { owner: 'owner', repo: 'repo' } }, {
          rest: { issues: {
            listComments: 'comments',
            createComment: async args => { effects.push(['create', args]); },
            updateComment: async args => { effects.push(['update', args]); },
          } },
          paginate: async (method, args) => {
            assert.equal(method, 'comments');
            effects.push(['comments', args]);
            return comments;
          },
        });
      } else assert.fail(`Unexpected coverage step ${name}`);
    }
  } };
}

test('merged policy-only PR with an empty association never resolves a destination or reads or publishes coverage', async () => {
  const value = coverageRouteFixture({ run: { pull_requests: [] }, jobs: [
    { name: CHECKS[0], status: 'completed', conclusion: 'skipped' },
    { name: 'Queue policy feedback', status: 'completed', conclusion: 'success' },
  ] });
  await value.execute();
  assert.deepEqual(value.producer.outputs, {});
  assert.match(value.producer.notices[0], /policy-only.*coverage was not produced/i);
  assert.deepEqual(value.destination.outputs, {});
  assert.deepEqual(value.destination.calls, []);
  assert.deepEqual(value.effects, []);
});

test('real coverage without a valid associated PR fails closed before artifact, report or GitHub comment effects', async () => {
  for (const pull_requests of [undefined, null, [], [{}], [{ number: 0 }], [{ number: -1 }],
    [{ number: '12' }], [{ number: 1.5 }], [{ number: Number.MAX_SAFE_INTEGER + 1 }]]) {
    const value = coverageRouteFixture({ run: { pull_requests } });
    await assert.rejects(value.execute(), /associated pull request/);
    assert.deepEqual(value.destination.outputs, {});
    assert.deepEqual(value.effects, []);
  }
});

test('valid ordinary and candidate coverage routes retain artifact, report and exact-destination publication', async () => {
  for (const run of [{}, { event: 'workflow_dispatch', pull_requests: [] }]) {
    for (const comments of [[], [
      { id: 21, user: { login: 'other-user' }, body: '<!-- portable-code-coverage -->' },
      { id: 22, user: { login: 'github-actions[bot]' }, body: '<!-- portable-code-coverage -->' },
    ]]) {
      const value = coverageRouteFixture({ run, comments });
      await value.execute();
      assert.equal(value.producer.outputs.ready, 'true');
      assert.equal(value.destination.outputs.number, run.event ? 17 : 12);
      assert.deepEqual(value.effects.slice(0, 2), ['artifact', 'report']);
      assert.equal(value.effects[2][0], 'comments');
      assert.equal(value.effects[2][1].issue_number, value.destination.outputs.number);
      assert.equal(value.effects[3][0], comments.length ? 'update' : 'create');
      if (comments.length) assert.equal(value.effects[3][1].comment_id, 22);
      else assert.equal(value.effects[3][1].issue_number, value.destination.outputs.number);
      assert.equal(value.effects[3][1].body, '<!-- portable-code-coverage -->\ncoverage summary');
      assert.equal(value.effects.length, 4);
    }
  }
});

test('denied candidate destinations and unknown producer states have no artifact, report or comment effects', async () => {
  for (const options of [
    { run: { event: 'workflow_dispatch', pull_requests: [] }, checks: [] },
    { run: { event: 'workflow_dispatch' }, checks: [{ app: { id: 42 }, external_id: 'other-ticket' }] },
    { run: { event: 'workflow_dispatch' }, checks: [{ app: { id: 7 }, external_id: '01234567-89ab-cdef-0123-456789abcdef' }] },
    { run: { event: 'workflow_dispatch', head_branch: 'topic' }, failure: /Invalid candidate/ },
    { jobs: [], failure: /exactly one completed/ },
    { jobs: [{ name: CHECKS[0], status: 'completed', conclusion: 'failure' }], failure: /did not succeed/ },
    { lookupFailure: new Error('Job lookup unavailable'), failure: /Job lookup unavailable/ },
  ]) {
    const value = coverageRouteFixture(options);
    if (options.failure) await assert.rejects(value.execute(), options.failure);
    else await value.execute();
    assert.deepEqual(value.effects, []);
  }
});

test('real coverage artifact and report failures propagate without publishing substitute coverage', async () => {
  for (const stage of ['artifact', 'report']) {
    const failure = new Error(`Missing coverage ${stage}`);
    const value = coverageRouteFixture({ [`${stage}Failure`]: failure });
    await assert.rejects(value.execute(), error => error === failure);
    assert.deepEqual(value.effects, stage === 'artifact' ? ['artifact'] : ['artifact', 'report']);
  }
});

test('coverage download and publication require producer readiness without hiding missing artifacts', () => {
  assert.ok(coverage.indexOf('- name: Verify coverage producer') < coverage.indexOf('- name: Resolve validated coverage destination'));
  assert.match(coverage, /name: Verify coverage producer\n        id: producer/);
  assert.match(coverage, /name: Resolve validated coverage destination\n        if: steps\.producer\.outputs\.ready == 'true'/);
  for (const name of ['Download coverage report', 'Post or update coverage comment']) {
    assert.ok(coverage.includes(`name: ${name}\n        if: steps.producer.outputs.ready == 'true' && steps.destination.outputs.number != ''`));
  }
  assert.match(coverage, /run-id: \$\{\{ github\.event\.workflow_run\.id \}\}/);
  assert.match(coverage, /name: coverage-report/);
  assert.match(coverage, /fs\.readFileSync\('coverage-report\/SummaryGithub\.md', 'utf8'\)/);
  assert.doesNotMatch(coverage, /continue-on-error|actions\/checkout|KORA_MERGE_QUEUE_MODE/);
});
