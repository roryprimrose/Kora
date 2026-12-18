const { test } = require('node:test');
const assert = require('node:assert/strict');
const { createHash } = require('node:crypto');
const fs = require('node:fs');
const path = require('node:path');
const { GitHubQueue, admit } = require('./github.cjs');
const { admitBatchTip } = require('./github.cjs');
const { manifestFor, digest } = require('./batch-policy.cjs');
const { CHECKS, GATE, STATE_BRANCH, WINDOWS_12_JOBS, DELIVERY_JOBS, UNIT_PR_JOBS, PARALLEL_PR_JOBS, PARALLEL_MAIN_JOBS,
  REJECTED_ADMISSION_JOBS } = require('./policy.cjs');
const BASE = 'a'.repeat(40);
const HEAD = 'b'.repeat(40);
const OTHER = 'c'.repeat(40);
const TICKET = '01234567-89ab-cdef-0123-456789abcdef';
const ENROLLED = '2026-01-01T00:00:00Z';
const UNIT_PR_SOURCE = '# merge-queue-job-schema: unit-pr-v1\n# merge-queue-delivery-schema: independent-v1\n';
const PARALLEL_PR_SOURCE = UNIT_PR_SOURCE.replace('unit-pr-v1', 'parallel-pr-v1');
const context = { repo: { owner: 'owner', repo: 'repo' }, eventName: 'workflow_dispatch',
  ref: 'refs/heads/main', sha: BASE };
const candidate = () => ({ number: 1, head: HEAD, base: BASE, ticket: TICKET,
  created: '2026-01-01T00:00:00Z', enrollment: ENROLLED, phase: 'dispatched', dispatchRecorded: true, checks: {} });
const state = () => ({ version: 1, active: candidate(), blocked: [] });
const pr = () => ({ state: 'open', draft: false, base: { ref: 'main' },
  head: { sha: HEAD, repo: { full_name: 'owner/repo' } }, auto_merge: { merge_method: 'squash' } });
const inputs = () => ({ queue_pr: '1', queue_head: HEAD, queue_base: BASE, queue_ticket: TICKET, app_id: '42' });
const error = status => Object.assign(new Error(`HTTP ${status}`), { status });
function batchState() {
  const active = { kind: 'batch', ticket: TICKET, base: BASE, head: OTHER, created: new Date(ENROLLED).toISOString(),
    phase: 'dispatched', dispatchRecorded: true, members: [{ number: 1, head: HEAD, enrollment: ENROLLED, review: null }],
    prefixes: [{ sha: OTHER, tree: HEAD }],
    inventory: { schema: 'windows-12-v1', blob: workflowContent().sha, jobs: [...WINDOWS_12_JOBS] } };
  active.digest = digest(manifestFor(active));
  return { version: 2, profile: 'batch-v1', active, blocked: [], completedTip: null, singletonRetries: [] };
}
function workflowContent(source = '# merge-queue-job-schema: windows-12-v1\n') {
  const bytes = Buffer.from(source);
  return { type: 'file', encoding: 'base64', content: bytes.toString('base64'),
    sha: createHash('sha1').update(`blob ${bytes.length}\0`).update(bytes).digest('hex') };
}

function fixture(overrides = {}) {
  const calls = [];
  const responses = {
    getRef: ({ ref }) => ({ object: { sha: ref === 'heads/main' ? BASE : OTHER } }),
    getContent: () => ({ type: 'file', encoding: 'base64', content: Buffer.from(JSON.stringify(state())).toString('base64') }),
    getBranchProtection: () => ({ enforce_admins: { enabled: true },
      required_status_checks: { strict: true, checks: [...CHECKS, GATE].map(name => ({ context: name, app_id: 42 })) } }),
    compareCommits: () => ({ status: 'ahead' }),
    getCommit: ({ ref }) => ({ sha: ref, commit: { tree: { sha: OTHER } } }),
    get: () => pr(),
    create: () => ({ id: 77, app: { id: 42 } }),
    createBlob: () => ({ sha: 'blob' }), createTree: () => ({ sha: 'tree' }),
    createCommit: () => ({ sha: 'newcommit' }), merge: () => ({ merged: true }),
    getWorkflowRun: () => ({ status: 'completed' }),
    ...overrides,
  };
  const groups = {
    git: ['getRef', 'createBlob', 'createTree', 'createCommit', 'updateRef', 'createRef', 'deleteRef'],
    repos: ['getContent', 'getBranchProtection', 'compareCommits', 'getCollaboratorPermissionLevel', 'getCommit', 'merge'],
    pulls: ['list', 'get', 'updateBranch', 'merge', 'listFiles'],
    checks: ['create', 'update', 'listForRef'],
    actions: ['createWorkflowDispatch', 'listWorkflowRuns', 'listJobsForWorkflowRunAttempt', 'cancelWorkflowRun', 'getWorkflowRun'],
  };
  const rest = {};
  for (const [group, names] of Object.entries(groups)) {
    rest[group] = Object.fromEntries(names.map(name => [name, async args => {
      calls.push([name, args]);
      return { data: await (responses[name]?.(args) ?? {}) };
    }]));
  }

  const github = { rest,
    paginate: async (method, args, transform) => {
      const response = await method(args);
      const data = Array.isArray(response.data) ? response.data : response.data.workflow_runs ?? response.data.jobs;
      assert.ok(Array.isArray(data), 'Octokit pagination returns a normalized array.');
      if (!transform) return data;
      const normalized = Object.assign([...data], { total_count: response.data.total_count });
      return [...transform({ ...response, data: normalized })];
    },
    graphql: async (query, args) => {
      calls.push(['graphql', args]);
      return { repository: { pullRequest: { reviewDecision: null, autoMergeRequest: { enabledAt: ENROLLED } } } };
    } };
  const core = { warning: message => calls.push(['warning', message]),
    info: message => calls.push(['info', message]) };
  return { github, core, calls, responses, api: new GitHubQueue(github, context, core, '42') };
}

test('workflow inventories separate unit and parallel candidates from full main qualification without losing schema identity', async () => {
  for (const [source, schema, main, candidate] of [
    [PARALLEL_PR_SOURCE, 'parallel-pr-v1', PARALLEL_MAIN_JOBS, PARALLEL_PR_JOBS],
    [PARALLEL_PR_SOURCE.replaceAll('\n', '\r\n'), 'parallel-pr-v1', PARALLEL_MAIN_JOBS, PARALLEL_PR_JOBS],
    [UNIT_PR_SOURCE, 'unit-pr-v1', DELIVERY_JOBS, UNIT_PR_JOBS],
    [UNIT_PR_SOURCE.replace('unit-pr-v1', 'windows-12-v1'), 'windows-12-delivery-v1', DELIVERY_JOBS, DELIVERY_JOBS],
    ['# merge-queue-job-schema: windows-12-v1\n', 'windows-12-v1', WINDOWS_12_JOBS, WINDOWS_12_JOBS],
  ]) {
    const content = workflowContent(source);
    const value = fixture({ getContent: () => content });
    assert.deepEqual(await value.api.workflowInventory(BASE), { blob: content.sha, schema, jobs: main });
    assert.deepEqual(await value.api.workflowInventory(BASE, true), { blob: content.sha, schema, jobs: candidate });
    assert.deepEqual(await value.api.expectedJobs(BASE), candidate);
    assert.deepEqual(await value.api.trustedInventory(BASE), { blob: content.sha, schema, jobs: candidate });
    assert.ok(value.calls.filter(call => call[0] === 'getContent').every(call => call[1].ref === BASE));
    assert.equal(value.calls.some(call => ['updateRef', 'merge', 'createWorkflowDispatch'].includes(call[0])), false);
  }
});

test('hourly dispatch pins the response-bearing API version and verifies the exact returned run URLs', async () => {
  const value = fixture();
  const data = { workflow_run_id: 123, run_url: 'https://api.github.com/repos/owner/repo/actions/runs/123',
    html_url: 'https://github.com/owner/repo/actions/runs/123' };
  let response = { status: 200, data };
  let requests = 0;
  value.github.rest.actions.createWorkflowDispatch = async params => {
    requests++;
    assert.deepEqual(params, { owner: 'owner', repo: 'repo', workflow_id: 'ci.yml', ref: 'main', inputs: {},
      headers: { 'X-GitHub-Api-Version': '2026-03-10' } });
    return response;
  };
  assert.equal(await value.api.dispatchHourlyMain({ sha: BASE }), 123);
  for (const invalid of [
    { status: 204 }, { status: 200, data: {} }, { status: 200, data: { ...data, workflow_run_id: 0 } },
    { status: 200, data: { ...data, run_url: 'https://api.github.com/repos/foreign/repo/actions/runs/123' } },
    { status: 200, data: { ...data, html_url: 'https://github.com/owner/repo/actions/runs/124' } },
  ]) {
    response = invalid;
    await assert.rejects(value.api.dispatchHourlyMain({ sha: BASE }), /ambiguous/);
  }
  const before = requests;
  await assert.rejects(value.api.dispatchHourlyMain({ sha: HEAD }), /source changed/);
  assert.equal(requests, before);
});

test('hourly workflow capability is explicit, versioned and does not change candidate or full main inventories', async () => {
  const source = PARALLEL_PR_SOURCE + '# main-validation-schema: hourly-v1\n';
  const content = workflowContent(source);
  const value = fixture({ getContent: () => content });
  assert.equal(await value.api.supportsHourlyMain(BASE), true);
  assert.deepEqual((await value.api.workflowInventory(BASE)).jobs, PARALLEL_MAIN_JOBS);
  assert.deepEqual((await value.api.trustedInventory(BASE)).jobs, PARALLEL_PR_JOBS);
  for (const invalid of [source.replace('hourly-v1', 'unknown'),
    source + '# main-validation-schema: hourly-v1\n', PARALLEL_PR_SOURCE]) {
    value.responses.getContent = () => workflowContent(invalid);
    assert.equal(await value.api.supportsHourlyMain(BASE), false);
  }
});

test('scheduled main qualification requires reviewed hourly source and every full execution gate', async () => {
  const run = { id: 9, run_attempt: 1, head_sha: BASE, status: 'completed', conclusion: 'success',
    event: 'schedule', head_branch: 'main', display_title: 'CI main' };
  const jobs = [...PARALLEL_MAIN_JOBS, 'Qualify completed batch tip'].map((name, index) => ({
    id: index + 1, name, status: 'completed', conclusion: 'success', run_id: 9, run_attempt: 1, head_sha: BASE }));
  const value = fixture({ getContent: () => workflowContent(PARALLEL_PR_SOURCE + '# main-validation-schema: hourly-v1\n'),
    listWorkflowRuns: () => ({ total_count: 1, workflow_runs: [run] }),
    listJobsForWorkflowRunAttempt: () => ({ total_count: jobs.length, jobs }) });
  assert.equal(await value.api.tipQualification({ sha: BASE }), null);
  assert.deepEqual((await value.api.tipQualification({ sha: BASE }, { allowScheduled: true })).qualification,
    { run: 9, source: BASE, job: jobs.length });
  value.api.mainBuildProfile = 'hourly-v1';
  assert.deepEqual((await value.api.tipQualification({ sha: BASE })).qualification,
    { run: 9, source: BASE, job: jobs.length });
  const partition = jobs.find(job => job.name.startsWith('Windows test partition ('));
  partition.conclusion = 'skipped';
  assert.equal((await value.api.tipQualification({ sha: BASE })).qualification, null);
  partition.conclusion = 'success';
  value.responses.getContent = () => workflowContent(PARALLEL_PR_SOURCE);
  assert.equal(await value.api.tipQualification({ sha: BASE }), null);
});

for (const [source, main, candidate] of [
  [UNIT_PR_SOURCE, DELIVERY_JOBS, UNIT_PR_JOBS],
  [PARALLEL_PR_SOURCE, PARALLEL_MAIN_JOBS, PARALLEL_PR_JOBS],
]) {
  test(`${source === UNIT_PR_SOURCE ? 'unit' : 'parallel'} candidate schema cannot qualify main without every producer and aggregate succeeding`, async () => {
    const run = { id: 9, run_attempt: 1, head_sha: BASE, status: 'completed', conclusion: 'success',
      event: 'push', head_branch: 'main', display_title: 'CI main' };
    const jobs = [...main, 'Qualify completed batch tip'].map((name, index) => ({
      id: index + 1, name, status: 'completed', conclusion: 'success', run_id: 9, run_attempt: 1, head_sha: BASE }));
    const value = fixture({ getContent: () => workflowContent(source),
      listWorkflowRuns: () => ({ total_count: 1, workflow_runs: [run] }),
      listJobsForWorkflowRunAttempt: () => ({ total_count: jobs.length, jobs }) });
    assert.deepEqual((await value.api.tipQualification({ sha: BASE })).qualification,
      { run: 9, source: BASE, job: jobs.length });
    for (const name of main) {
      for (const change of ['missing', 'duplicate', 'skipped', 'failure']) {
        const saved = structuredClone(jobs);
        const index = jobs.findIndex(job => job.name === name);
        if (change === 'missing') jobs.splice(index, 1);
        else if (change === 'duplicate') jobs.push({ ...jobs[index], id: 999 });
        else jobs[index].conclusion = change;
        assert.equal((await value.api.tipQualification({ sha: BASE })).qualification, null, `${name}/${change}`);
        jobs.splice(0, jobs.length, ...saved);
      }
    }
    for (const job of jobs.filter(job => !candidate.includes(job.name)
      && job.name !== 'Qualify completed batch tip')) job.conclusion = 'skipped';
    assert.equal((await value.api.tipQualification({ sha: BASE })).qualification, null);
  });
}

test('batch admission rejects schema confusion among full historical, unit-only and parallel frozen inventories', async () => {
  const inventories = [['windows-12-delivery-v1', UNIT_PR_SOURCE.replace('unit-pr-v1', 'windows-12-v1'), DELIVERY_JOBS],
    ['unit-pr-v1', UNIT_PR_SOURCE, UNIT_PR_JOBS], ['parallel-pr-v1', PARALLEL_PR_SOURCE, PARALLEL_PR_JOBS]];
  for (const [sourceSchema, source] of inventories) {
    for (const [schema, , jobs] of inventories) {
      const queue = batchState();
      queue.active.inventory = { schema, blob: workflowContent(source).sha, jobs: [...jobs] };
      queue.active.digest = digest(manifestFor(queue.active));
      const value = fixture({ getContent: ({ path: file }) => file === '.github/workflows/ci.yml'
        ? workflowContent(source) : workflowContent(JSON.stringify(queue)),
        get: () => ({ ...pr(), mergeable: true }),
        getCommit: ({ ref }) => ({ sha: ref, parents: [], commit: { tree: { sha: HEAD } } }) });
      const dispatch = { ...inputs(), queue_head: OTHER, queue_batch: queue.active.digest, profile: 'batch-v1' };
      const operation = () => admit({ github: value.github, context, inputs: dispatch });
      if (schema === sourceSchema) assert.equal(await operation(), OTHER);
      else await assert.rejects(operation(), /inventory changed/);
    }
  }
});

test('completed-source records are saved atomically with state and preserved by subsequent ordinary saves', async () => {
  const tip = { delivery: 'independent-v1', sha: BASE, tree: HEAD, base: OTHER, combined: HEAD,
    ticket: TICKET, validation: { run: 42, attempt: 1, source: HEAD, workflow: OTHER,
      inventory: BASE, schema: 'windows-12-delivery-v1' } };
  const queue = { version: 2, profile: 'batch-v1', active: null, blocked: [],
    completedTip: tip, deliveryProfile: 'independent-v1', singletonRetries: [] };
  const record = require('./delivery.cjs').releaseRecord(tip);
  let stored;
  const value = fixture({ createCommit: () => ({ sha: 'd'.repeat(40) }), getContent: ({ path }) => {
    if (path === 'queue.json') return workflowContent(JSON.stringify(queue));
    if (!stored) throw error(404);
    return workflowContent(JSON.stringify(stored));
  } });
  const loaded = await value.api.load();
  loaded.completedTip.qualificationRequested = true;
  await value.api.save(loaded);
  const first = value.calls.find(call => call[0] === 'createTree')[1];
  assert.equal(first.base_tree, OTHER);
  assert.deepEqual(first.tree.map(entry => entry.path), ['queue.json', `releases/${BASE}.json`]);
  assert.ok(value.calls.find(call => call[0] === 'createBlob' && call[1].content === `${JSON.stringify(record)}\n`));
  stored = record;
  value.responses.getRef = ({ ref }) => ({ object: { sha: ref === 'heads/main' ? BASE : 'd'.repeat(40) } });
  loaded.completedTip.qualificationOwner = { run: 99, source: BASE, attempt: 1 };
  await value.api.save(loaded);
  assert.deepEqual(value.calls.filter(call => call[0] === 'createTree').at(-1)[1].tree.map(entry => entry.path), ['queue.json']);
  stored = { ...record, ticket: '11111111-1111-1111-1111-111111111111' };
  loaded.completedTip.qualification = { run: 99, job: 100, source: BASE };
  const writes = value.calls.filter(call => call[0] === 'updateRef').length;
  await assert.rejects(value.api.save(loaded), /Immutable/);
  assert.equal(value.calls.filter(call => call[0] === 'updateRef').length, writes);
});

test('independent main admission accepts a recorded reachable final source despite a new active candidate, not an intermediate prefix', async () => {
  const record = { schema: 'completed-source-v1', source: BASE, tree: HEAD, base: OTHER, combined: HEAD,
    ticket: TICKET, validation: { run: 42, attempt: 1, source: HEAD, workflow: OTHER,
      inventory: BASE, schema: 'windows-12-delivery-v1' } };
  const queue = batchState();
  const value = fixture({ getContent: ({ path }) => path === 'queue.json'
    ? workflowContent(JSON.stringify(queue)) : workflowContent(JSON.stringify(record)) });
  assert.equal(await admitBatchTip({ github: value.github, context, appId: 42, deliveryProfile: 'independent-v1' }), true);
  value.responses.getContent = ({ path }) => {
    if (path !== 'queue.json') throw error(404);
    return workflowContent(JSON.stringify(queue));
  };
  assert.equal(await admitBatchTip({ github: value.github, context, appId: 42, deliveryProfile: 'independent-v1' }), false);
  assert.ok(!value.calls.some(call => ['updateRef', 'createWorkflowDispatch', 'merge'].includes(call[0])));
});

test('candidate packaging diff must prove exact admitted ancestry and never treats truncated impact as ordinary', async () => {
  const value = fixture();
  for (const data of [{}, { status: 'ahead', files: [{ filename: 'src/X.cs', status: 'modified' }] },
    { status: 'diverged', base_commit: { sha: BASE }, merge_base_commit: { sha: BASE }, files: [] }]) {
    value.responses.compareCommits = () => data;
    assert.equal((await value.api.candidatePackaging(BASE, HEAD)).build, true);
  }
  value.responses.compareCommits = () => ({ status: 'ahead', base_commit: { sha: BASE },
    merge_base_commit: { sha: BASE }, files: [{ filename: 'src/X.cs', status: 'modified' }] });
  assert.equal((await value.api.candidatePackaging(BASE, HEAD)).build, false);
});

test('independent main early failure is negative terminal evidence, not successful qualification or a permanent lane dependency', async () => {
  const { REJECTED_DELIVERY_JOBS } = require('./policy.cjs');
  const workflow = fs.readFileSync(path.join(__dirname, 'fixtures', 'ci-3ed51a1b.yml'), 'utf8').replaceAll('\r\n', '\n');
  const run = { id: 42, run_attempt: 1, head_sha: BASE, head_branch: 'main', event: 'push',
    display_title: 'CI main', status: 'completed', conclusion: 'failure' };
  const jobs = REJECTED_DELIVERY_JOBS.map((name, index) => ({ id: index + 1, name,
    run_id: 42, run_attempt: 1, head_sha: BASE, status: 'completed',
    conclusion: name === 'Admit CI execution' ? 'success' : name === 'Resolve build version' ? 'failure' : 'skipped' }));
  const value = fixture({ getContent: () => workflowContent(workflow),
    listWorkflowRuns: () => ({ total_count: 1, workflow_runs: [run] }),
    listJobsForWorkflowRunAttempt: () => ({ total_count: jobs.length, jobs }) });
  value.api.independent = true;
  const observation = await value.api.tipQualification({ sha: BASE });
  assert.equal(observation.provisional, false);
  assert.equal(observation.terminal, true);
  assert.equal(observation.qualification, null);
  jobs.pop();
  assert.equal((await value.api.tipQualification({ sha: BASE })).terminal, false);
  assert.ok(!value.calls.some(call => ['updateRef', 'createWorkflowDispatch', 'merge'].includes(call[0])));
});

  test('batch protection is a separate explicit App-owned admission-only profile; current four-check default is unchanged', async () => {
    const value = fixture();
    await value.api.verifyProtection();
    await assert.rejects(value.api.verifyProtection('batch-v1'), /separately authorized/);
    const protection = value.responses.getBranchProtection();
    protection.required_status_checks.checks = [{ context: 'Merge admission', app_id: 42 }];
    value.responses.getBranchProtection = () => protection;
    await value.api.verifyProtection('batch-v1');
    await assert.rejects(value.api.verifyProtection(), /missing/);
    protection.required_status_checks.checks[0].app_id = 99;
    await assert.rejects(value.api.verifyProtection('batch-v1'), /missing/);
  });

  test('synthetic adapter uses only trusted GitHub merge/ref operations and reconciles ambiguous responses by exact parents', async () => {
    for (const ambiguous of [false, true]) {
      let ref = null;
      let requests = 0;
      const value = fixture({
        getRef: () => { if (!ref) throw error(404); return { object: { sha: ref } }; },
        createRef: args => { ref = args.sha; return {}; },
        merge: () => { requests++; ref = OTHER; if (ambiguous) throw error(502); return {}; },
        getCommit: ({ ref: source }) => ({ sha: source, commit: { tree: { sha: HEAD } },
          parents: [{ sha: BASE }, { sha: HEAD }] }),
      });
      const active = batchState().active;
      if (ambiguous) await assert.rejects(value.api.syntheticPrefix(active, 0), /502/);
      assert.deepEqual(await value.api.syntheticPrefix(active, 0), { sha: OTHER, tree: HEAD });
      assert.equal(requests, 1);
      assert.deepEqual(value.calls.filter(call => call[0] === 'createRef').map(call => call[1]), [{
        owner: 'owner', repo: 'repo', ref: `refs/heads/automation/merge-queue-batch/${TICKET}/1`, sha: BASE }]);
      assert.ok(!value.calls.some(call => ['updateRef', 'createBlob', 'createTree', 'createCommit', 'dispatch'].includes(call[0])));
      value.responses.getCommit = ({ ref: source }) => ({ sha: source, commit: { tree: { sha: HEAD } },
        parents: [{ sha: HEAD }, { sha: BASE }] });
      await assert.rejects(value.api.syntheticPrefix(active, 0), /parent identities/);
    }
  });

  test('terminal cleanup names only exact ticket refs, including a possible uncheckpointed prefix', async () => {
    const ref = prefix => `heads/automation/merge-queue-batch/${TICKET}/${prefix}`;
    const value = fixture({
      deleteRef: args => {
        if (args.ref === ref(1)) throw error(404);
        if (args.ref === ref(2) || args.ref === ref(4)) throw error(422);
        if (args.ref === ref(3)) throw error(403);
      },
      getRef: args => {
        if (args.ref === ref(2)) throw error(404);
        return { object: { sha: BASE } };
      },
    });
    const prefixes = Array(4).fill({ sha: OTHER, tree: HEAD });
    await assert.rejects(value.api.cleanupBatchRefs({ ticket: '../main', prefixes }), /Invalid terminal batch/);
    assert.deepEqual(value.calls, []);
    await value.api.cleanupBatchRefs({ ticket: TICKET, prefixes });
    assert.deepEqual(value.calls.filter(([method]) => method === 'deleteRef').map(([, args]) => args),
      [1, 2, 3, 4, 5].map(prefix => ({ owner: 'owner', repo: 'repo', ref: ref(prefix) })));
    assert.deepEqual(value.calls.filter(([method]) => method === 'warning').map(([, message]) => message), [
      `Could not delete ${ref(3)} after batch release (HTTP 403).`,
      `Could not delete ${ref(4)} after batch release (HTTP 422).`,
    ]);
  });

  test('synthetic merge response identifies the immutable prefix even while the ref still reports its old tip', async () => {
    const value = fixture({
      getRef: () => ({ object: { sha: BASE } }),
      merge: () => ({ sha: OTHER }),
      getCommit: ({ ref }) => ({ sha: ref, commit: { tree: { sha: HEAD } },
        parents: ref === OTHER ? [{ sha: BASE }, { sha: HEAD }] : [{ sha: 'e'.repeat(40) }] }),
      compareCommits: () => ({ status: 'diverged' }),
    });
    assert.deepEqual(await value.api.syntheticPrefix(batchState().active, 0), { sha: OTHER, tree: HEAD });
    assert.equal(value.calls.filter(call => call[0] === 'merge').length, 1);
    assert.equal(value.calls.filter(call => call[0] === 'getRef').length, 1);
    assert.deepEqual(value.calls.filter(call => call[0] === 'getCommit').map(call => call[1].ref), [OTHER]);
  });

  test('synthetic merge response cannot replace exact parent or commit identity validation', async () => {
    for (const kind of ['malformed-sha', 'array-sha', 'wrong-identity', 'wrong-parents', 'old-tip', 'unrelated-head']) {
      const value = fixture({
        getRef: () => ({ object: { sha: BASE } }),
        merge: () => ({ sha: kind === 'array-sha' ? [OTHER] : kind === 'malformed-sha' ? null
          : kind === 'old-tip' ? BASE : kind === 'unrelated-head' ? HEAD : OTHER }),
        getCommit: ({ ref }) => ({ sha: kind === 'wrong-identity' ? BASE : ref,
          commit: { tree: { sha: HEAD } }, parents: ref !== OTHER ? [{ sha: 'e'.repeat(40) }]
            : kind === 'wrong-parents' ? [{ sha: HEAD }, { sha: BASE }] : [{ sha: BASE }, { sha: HEAD }] }),
        compareCommits: () => ({ status: 'diverged' }),
      });
      await assert.rejects(value.api.syntheticPrefix(batchState().active, 0),
        ['malformed-sha', 'array-sha'].includes(kind) ? /synthetic merge identity/ : kind === 'wrong-identity'
          ? /Incomplete commit/ : /parent identities/);
      assert.equal(value.calls.filter(call => call[0] === 'merge').length, 1, kind);
    }
  });

  test('synthetic response without a commit identity still requires observed ref ancestry', async () => {
    for (const contained of [false, true]) {
      const value = fixture({
        getRef: () => ({ object: { sha: BASE } }),
        merge: () => undefined,
        getCommit: ({ ref }) => ({ sha: ref, commit: { tree: { sha: HEAD } },
          parents: [{ sha: OTHER }] }),
        compareCommits: () => ({ status: contained ? 'ahead' : 'diverged' }),
      });
      if (contained)
        assert.deepEqual(await value.api.syntheticPrefix(batchState().active, 0), { sha: BASE, tree: HEAD });
      else await assert.rejects(value.api.syntheticPrefix(batchState().active, 0), /parent identities/);
      assert.equal(value.calls.filter(call => call[0] === 'getRef').length, 2);
      assert.equal(value.calls.filter(call => call[0] === 'merge').length, 1);
    }
  });

  test('synthetic conflicts and unknown commit metadata cannot manufacture candidate trees', async () => {
    const value = fixture({ getRef: () => ({ object: { sha: BASE } }), merge: () => { throw error(409); } });
    assert.equal(await value.api.syntheticPrefix(batchState().active, 0), null);
    for (const commit of [{}, { sha: OTHER }, { sha: OTHER, commit: { tree: { sha: HEAD } }, parents: [{}] }]) {
      value.responses.getCommit = () => commit;
      await assert.rejects(value.api.commitInfo(OTHER), /Incomplete/);
    }
  });

  test('expected base updates require exact parents/tree, verified commit and the configured App bot, not an author change', async () => {
    const member = batchState().active.members[0];
    const value = fixture({
      get: () => ({ ...pr(), head: { ...pr().head, sha: OTHER } }),
      getCommit: () => ({ sha: OTHER, commit: { tree: { sha: HEAD }, verification: { verified: true } },
        parents: [{ sha: HEAD }, { sha: BASE }], author: { login: 'queue[bot]' } }),
      listForRef: () => [{ app: { id: 42, slug: 'queue' } }],
    });
    assert.equal(await value.api.expectedUpdate(member, BASE, HEAD), OTHER);
    for (const change of ['parents', 'tree', 'verified', 'author', 'app']) {
      const data = { sha: OTHER, commit: { tree: { sha: HEAD }, verification: { verified: true } },
        parents: [{ sha: HEAD }, { sha: BASE }], author: { login: 'queue[bot]' } };
      if (change === 'parents') data.parents.reverse();
      if (change === 'tree') data.commit.tree.sha = BASE;
      if (change === 'verified') data.commit.verification.verified = false;
      if (change === 'author') data.author.login = 'author';
      value.responses.getCommit = () => data;
      value.responses.listForRef = () => [{ app: { id: change === 'app' ? 99 : 42, slug: 'queue' } }];
      await assert.rejects(value.api.expectedUpdate(member, BASE, HEAD), /expected queue-App/);
    }
  });

  test('batch changed-file inventory is complete and bounded; truncation and duplicates cannot hide control changes', async () => {
    const source = () => ({ ...pr(), number: 1, base: { ref: 'main', sha: BASE }, changed_files: 2 });
    const value = fixture({ get: source,
      listFiles: () => [{ filename: 'src/feature.cs' }, { filename: '.github/workflows/ci.yml' }] });
    assert.deepEqual(await value.api.files(1), ['src/feature.cs', '.github/workflows/ci.yml']);
    value.responses.listFiles = () => [{ filename: 'src/feature.cs' },
      { filename: 'docs/old-policy.txt', previous_filename: 'eng/merge-queue/policy.cjs' }];
    assert.deepEqual(await value.api.files(1), ['src/feature.cs', 'docs/old-policy.txt', 'eng/merge-queue/policy.cjs']);
    for (const count of [undefined, null, -1, 0.5, '0', 3000, 3001]) {
      value.responses.get = () => ({ ...source(), changed_files: count });
      await assert.rejects(value.api.files(1), /inventory/);
    }
    value.responses.get = source;
    for (const files of [[{ filename: 'one' }], [{ filename: 'one' }, { filename: 'one' }]]) {
      value.responses.listFiles = () => files;
      await assert.rejects(value.api.files(1), /Incomplete or duplicate/);
    }
  });

  test('complete zero-file inventory is read and bound to the exact live source and base', async () => {
    const source = () => ({ ...pr(), number: 1, base: { ref: 'main', sha: BASE }, changed_files: 0 });
    const value = fixture({ get: source, listFiles: () => [] });
    assert.deepEqual(await value.api.files(1, source()), []);
    assert.equal(value.calls.filter(([name]) => name === 'listFiles').length, 1);
    assert.equal(value.calls.filter(([name]) => name === 'get').length, 2);
    value.responses.listFiles = () => [{ filename: 'unexpected' }];
    await assert.rejects(value.api.files(1, source()), /Incomplete/);
    value.responses.listFiles = () => { throw error(403); };
    await assert.rejects(value.api.files(1, source()), /HTTP 403/);
    value.responses.listFiles = () => ({ files: [] });
    await assert.rejects(value.api.files(1, source()));
    value.github.paginate = async () => undefined;
    await assert.rejects(value.api.files(1, source()), /inventory is unavailable/);
  });

  test('file inventory rejects foreign, stale, malformed or changing source and base metadata', async () => {
    const source = () => ({ ...pr(), number: 1, base: { ref: 'main', sha: BASE }, changed_files: 0 });
    const changes = [
      value => { value.number = 2; },
      value => { value.head.sha = OTHER; },
      value => { value.head.sha = undefined; },
      value => { value.head.repo.full_name = 'foreign/repo'; },
      value => { value.base.sha = OTHER; },
      value => { value.base.sha = undefined; },
      value => { value.base.ref = 'other'; },
      value => { value.changed_files = 1; },
    ];
    for (const change of changes) {
      for (const stage of ['initial', 'readback']) {
        let reads = 0;
        const value = fixture({ get: () => {
          const current = source();
          if (stage === 'initial' || reads++ > 0) change(current);
          return current;
        }, listFiles: () => [] });
        await assert.rejects(value.api.files(1, source()), /inventory|source|metadata/i);
      }
    }
    for (const files of [[null], [{}], [{ filename: '' }], [{ filename: 'ok', previous_filename: '' }]]) {
      const current = { ...source(), changed_files: 1 };
      const value = fixture({ get: () => current, listFiles: () => files });
      await assert.rejects(value.api.files(1, current), /Malformed/);
    }
  });

  test('batch dispatch admits only the frozen live manifest and returns combined source, never an individual source', async () => {
    const state = batchState();
    const value = fixture({
      getContent: ({ path: file }) => file === '.github/workflows/ci.yml' ? workflowContent()
        : { type: 'file', encoding: 'base64', content: Buffer.from(JSON.stringify(state)).toString('base64') },
      get: () => ({ ...pr(), mergeable: true }),
      getCommit: () => ({ sha: OTHER, commit: { tree: { sha: HEAD } }, parents: [] }),
    });
    const dispatch = { ...inputs(), queue_head: OTHER, queue_batch: state.active.digest, profile: 'batch-v1' };
    assert.equal(await admit({ github: value.github, context, inputs: dispatch }), OTHER);
    assert.equal(value.calls.some(call => ['merge', 'createRef', 'updateBranch'].includes(call[0])), false);
    for (const change of ['head', 'base', 'ticket', 'manifest', 'pr', 'profile']) {
      const changed = { ...dispatch };
      changed[{ head: 'queue_head', base: 'queue_base', ticket: 'queue_ticket',
        manifest: 'queue_batch', pr: 'queue_pr', profile: 'profile' }[change]] = change === 'pr' ? '2' : 'unknown';
      await assert.rejects(admit({ github: value.github, context, inputs: changed }));
    }
    for (const change of ['enrollment', 'review', 'head', 'mergeability', 'workflow']) {
      value.github.graphql = async () => ({ repository: { pullRequest: { reviewDecision: change === 'review'
        ? 'CHANGES_REQUESTED' : null, autoMergeRequest: change === 'enrollment' ? null : { enabledAt: ENROLLED } } } });
      value.responses.get = () => ({ ...pr(), mergeable: change === 'mergeability' ? null : true,
        head: { ...pr().head, sha: change === 'head' ? OTHER : HEAD } });
      value.responses.getContent = ({ path: file }) => file === '.github/workflows/ci.yml'
        ? workflowContent(change === 'workflow' ? '# merge-queue-job-schema: unknown\n' : undefined)
        : { type: 'file', encoding: 'base64', content: Buffer.from(JSON.stringify(state)).toString('base64') };
      await assert.rejects(admit({ github: value.github, context, inputs: dispatch }));
    }
  });

  test('main/tag/manual admission suppresses every active prefix and unknown main while accepting only the completed actual tip', async () => {
    const state = batchState();
    const value = fixture({ getContent: () => ({ type: 'file', encoding: 'base64',
      content: Buffer.from(JSON.stringify(state)).toString('base64') }) });
    const options = { github: value.github, context, appId: 42 };
    assert.equal(await admitBatchTip(options), false);
    state.active = null;
    assert.equal(await admitBatchTip(options), false);
    state.completedTip = { sha: BASE, tree: HEAD, ticket: TICKET };
    assert.equal(await admitBatchTip(options), true);
    assert.equal(await admitBatchTip({ ...options, context: { ...context, sha: HEAD } }), false);
    value.responses.getRef = ({ ref }) => ({ object: { sha: ref === 'heads/main' ? OTHER : HEAD } });
    assert.equal(await admitBatchTip(options), false);
  });

  test('tip qualification requires complete actual-source jobs and the unique successful publication join', async () => {
    const run = { id: 9, run_attempt: 1, head_sha: BASE, status: 'completed', conclusion: 'success',
      event: 'push', head_branch: 'main', display_title: 'CI main' };
    const jobs = [...WINDOWS_12_JOBS, 'Qualify completed batch tip'].map((name, index) => ({
      id: index + 1, name, status: 'completed', conclusion: 'success', run_id: 9, run_attempt: 1, head_sha: BASE }));
    const value = fixture({ getContent: () => workflowContent(),
      listWorkflowRuns: () => ({ total_count: 1, workflow_runs: [run] }),
      listJobsForWorkflowRunAttempt: () => ({ total_count: jobs.length, jobs }) });
    assert.deepEqual((await value.api.tipQualification({ sha: BASE }))?.qualification,
      { run: 9, source: BASE, job: jobs.length });
    for (const name of [...WINDOWS_12_JOBS, 'Qualify completed batch tip']) {
      const target = jobs.find(job => job.name === name);
      target.conclusion = 'skipped';
      assert.equal((await value.api.tipQualification({ sha: BASE }))?.qualification ?? null, null, name);
      target.conclusion = 'success';
    }
    jobs.push({ ...jobs.at(-1), id: 999 });
    assert.equal((await value.api.tipQualification({ sha: BASE }))?.qualification ?? null, null);
  });

  test('qualification observes queued first attempts and reconciles missing owner listings without dispatch', async () => {
    const run = { id: 9, run_attempt: 1, head_sha: BASE, status: 'queued', conclusion: null,
      event: 'workflow_dispatch', head_branch: 'main', display_title: 'CI main' };
    const value = fixture({ getContent: () => workflowContent(),
      listWorkflowRuns: () => ({ total_count: 1, workflow_runs: [run] }),
      listJobsForWorkflowRunAttempt: () => ({ total_count: 0, jobs: [] }),
      getWorkflowRun: () => run });
    const observation = await value.api.tipQualification({ sha: BASE });
    assert.deepEqual(observation.owner, { run: 9, source: BASE, attempt: 1 });
    assert.equal(observation.qualification, null);
    assert.equal(observation.terminal, false);
    assert.equal(value.calls.find(call => call[0] === 'listWorkflowRuns')[1].status, undefined);
    value.responses.listWorkflowRuns = () => ({ total_count: 0, workflow_runs: [] });
    const tip = { sha: BASE, qualificationOwner: observation.owner };
    assert.deepEqual(await value.api.tipQualification(tip), observation);
    for (const change of ['source', 'attempt', 'branch', 'event', 'title', 'id']) {
      value.responses.getWorkflowRun = () => ({ ...run, ...{
        source: { head_sha: OTHER }, attempt: { run_attempt: 2 }, branch: { head_branch: 'tag' },
        event: { event: 'pull_request' }, title: { display_title: 'Merge queue batch [ticket]' }, id: { id: 10 },
      }[change] });
      await assert.rejects(value.api.tipQualification(tip), /owner/);
    }
    assert.equal(value.calls.some(call => ['createWorkflowDispatch', 'cancelWorkflowRun'].includes(call[0])), false);
  });

  test('qualification holds a failed owner until exact terminal jobs and adopts only observed fresh first-attempt work', async () => {
    const run = { id: 9, run_attempt: 1, head_sha: BASE, status: 'completed', conclusion: 'failure',
      event: 'push', head_branch: 'main', display_title: 'CI main' };
    const jobs = WINDOWS_12_JOBS.map((name, index) => ({ id: index + 1, name,
      status: 'completed', conclusion: 'failure', run_id: 9, run_attempt: 1, head_sha: BASE }));
    jobs.at(-1).status = 'in_progress';
    const replacement = { ...run, id: 10, event: 'workflow_dispatch', status: 'queued', conclusion: null };
    const value = fixture({ getContent: () => workflowContent(),
      listWorkflowRuns: () => ({ total_count: 2, workflow_runs: [replacement, run] }),
      listJobsForWorkflowRunAttempt: ({ run_id }) => {
        const observed = run_id === 9 ? jobs : [{ id: 100, name: 'Resolve build version',
          status: 'in_progress', conclusion: null, run_id: 10, run_attempt: 1, head_sha: BASE }];
        return { total_count: observed.length, jobs: observed };
      } });
    const tip = { sha: BASE, qualificationOwner: { run: 9, source: BASE, attempt: 1 } };
    assert.equal((await value.api.tipQualification(tip)).owner.run, 9);
    jobs.at(-1).status = 'completed';
    assert.equal((await value.api.tipQualification(tip)).owner.run, 10);
    replacement.run_attempt = 2;
    assert.equal((await value.api.tipQualification(tip)).owner.run, 9);
    replacement.run_attempt = 1;
    value.responses.listWorkflowRuns = () => { throw error(503); };
    await assert.rejects(value.api.tipQualification(tip), /503/);
    assert.equal(value.calls.some(call => ['createWorkflowDispatch', 'cancelWorkflowRun'].includes(call[0])), false);
  });

  test('ordinary push suppression never owns qualification; missing source jobs wait without pretending to be suppression', async () => {
    const run = { id: 9, run_attempt: 1, head_sha: BASE, status: 'in_progress', conclusion: null,
      event: 'push', head_branch: 'main', display_title: 'CI main' };
    const jobs = ['Admit CI execution', 'Resolve build version', 'Qualify completed batch tip']
      .map((name, index) => ({ id: index + 1, name, status: 'completed',
        conclusion: index ? 'skipped' : 'success', run_id: 9, run_attempt: 1, head_sha: BASE }));
    const value = fixture({ getContent: () => workflowContent(),
      listWorkflowRuns: () => ({ total_count: 1, workflow_runs: [run] }),
      listJobsForWorkflowRunAttempt: () => ({ total_count: jobs.length, jobs }) });
    assert.equal((await value.api.tipQualification({ sha: BASE })).provisional, true);
    Object.assign(run, { status: 'completed', conclusion: 'success' });
    assert.equal(await value.api.tipQualification({ sha: BASE }), null);
    jobs.pop();
    assert.equal((await value.api.tipQualification({ sha: BASE })).provisional, true);
    jobs[1].conclusion = 'success';
    const full = await value.api.tipQualification({ sha: BASE });
    assert.equal(full.provisional, false);
    assert.equal(full.qualification, null);
    assert.equal(full.terminal, false);
    assert.equal(value.calls.some(call => ['createWorkflowDispatch', 'cancelWorkflowRun'].includes(call[0])), false);
  });

test('terminal failed publication exposes blocked health only with complete physical evidence and yields to observed recovery', async () => {
  const source = '042232e948053c44bbc5f3b92bd6a7eda486a3a3';
  const run = { id: 41876386020, run_attempt: 1, head_sha: source, status: 'completed',
    conclusion: 'failure', event: 'workflow_dispatch', head_branch: 'main', display_title: 'CI main',
    path: '.github/workflows/ci.yml', repository: { full_name: 'owner/repo' },
    head_repository: { full_name: 'owner/repo' } };
  const jobs = [...DELIVERY_JOBS, 'Publish completed batch release', 'Qualify completed batch tip']
    .map((name, index) => ({ id: index + 1, name, status: 'completed', conclusion: 'success',
      run_id: run.id, run_attempt: 1, head_sha: source }));
  const publisher = jobs.find(job => job.name === 'Publish completed batch release');
  Object.assign(publisher, { id: 126747376970, conclusion: 'failure' });
  Object.assign(jobs.at(-1), { id: 126749535286, conclusion: 'failure' });
  const tip = { sha: source, qualificationOwner: { run: run.id, source, attempt: 1 } };
  const runs = [run];
  const value = fixture({ getContent: () => workflowContent(
    '# merge-queue-job-schema: windows-12-v1\n# merge-queue-delivery-schema: independent-v1\n'),
    listWorkflowRuns: () => ({ total_count: runs.length, workflow_runs: runs }),
    listJobsForWorkflowRunAttempt: ({ run_id }) => {
      const observed = run_id === run.id ? jobs : jobs.map(job => ({ ...job, run_id, conclusion: 'success' }));
      return { total_count: observed.length, jobs: observed };
    } });
  const blocked = { status: 'BLOCKED_PUBLICATION', source, run: run.id, attempt: 1,
    job: publisher.id, conclusion: 'failure', recovery: 'authorized-recovery-required' };
  assert.deepEqual((await value.api.tipQualification(tip)).health, blocked);
  for (const change of ['pending', 'missing', 'duplicate', 'cancelled-not-quiescent', 'wrong-source', 'wrong-attempt',
    'wrong-repository', 'wrong-workflow']) {
    const saved = structuredClone(jobs);
    const target = jobs.find(job => job.name === 'Publish completed batch release');
    if (change === 'pending') run.status = 'in_progress';
    if (change === 'missing') jobs.shift();
    if (change === 'duplicate') jobs.push({ ...target, id: 999 });
    if (change === 'cancelled-not-quiescent') {
      target.conclusion = 'cancelled';
      jobs[0].status = 'in_progress';
    }
    if (change === 'wrong-source') target.head_sha = OTHER;
    if (change === 'wrong-attempt') target.run_attempt = 2;
    if (change === 'wrong-repository') run.repository.full_name = 'untrusted/fork';
    if (change === 'wrong-workflow') run.path = '.github/workflows/forged.yml';
    if (['wrong-source', 'wrong-attempt'].includes(change)) await assert.rejects(value.api.tipQualification(tip), /identity/);
    else assert.equal((await value.api.tipQualification(tip)).health, undefined, change);
    jobs.splice(0, jobs.length, ...saved);
    run.status = 'completed';
    run.repository.full_name = 'owner/repo';
    run.path = '.github/workflows/ci.yml';
  }
  value.responses.listWorkflowRuns = () => { throw error(503); };
  await assert.rejects(value.api.tipQualification(tip), /503/);
  value.responses.listWorkflowRuns = () => ({ total_count: runs.length, workflow_runs: runs });
  runs.push({ ...run, id: run.id + 1, status: 'in_progress', conclusion: null });
  const pendingRecovery = await value.api.tipQualification(tip);
  assert.equal(pendingRecovery.owner.run, run.id + 1);
  assert.equal(pendingRecovery.health, undefined);
  assert.equal(pendingRecovery.qualification, null);
  Object.assign(runs.at(-1), { status: 'completed', conclusion: 'success' });
  const recovery = await value.api.tipQualification(tip);
  assert.equal(recovery.health, undefined);
  assert.equal(recovery.qualification.run, run.id + 1);
  assert.equal(value.calls.some(call => ['createWorkflowDispatch', 'cancelWorkflowRun'].includes(call[0])), false);
});
test('App check protection must include every required identity, strict freshness and administrators', async () => {
  await fixture().api.verifyProtection();
  for (const missing of ['strict', 'admins', ...CHECKS, GATE, 'source']) {
    const value = fixture();
    const protection = value.responses.getBranchProtection();
    if (missing === 'strict') protection.required_status_checks.strict = false;
    else if (missing === 'admins') protection.enforce_admins.enabled = false;
    else if (missing === 'source') protection.required_status_checks.checks[0].app_id = 123;
    else protection.required_status_checks.checks = protection.required_status_checks.checks.filter(item => item.context !== missing);
    value.responses.getBranchProtection = () => protection;
    await assert.rejects(value.api.verifyProtection());
  }
  for (const id of ['', 'unknown', '-1', '0']) assert.throws(() => new GitHubQueue({}, context, {}, id));
});

test('only a genuinely missing state ref bootstraps; access failures and malformed state propagate', async () => {
  const missing = fixture({ getRef: () => { throw error(404); } });
  assert.deepEqual(await missing.api.load(), { version: 1, active: null, blocked: [] });
  for (const status of [401, 403, 500]) await assert.rejects(fixture({ getRef: () => { throw error(status); } }).api.load());
  for (const data of [{ type: 'dir' }, { type: 'file', encoding: 'base64', content: Buffer.from('{}').toString('base64') },
    { type: 'file', encoding: 'base64', content: Buffer.from('{broken').toString('base64') }]) {
    await assert.rejects(fixture({ getContent: () => data }).api.load());
  }
});

test('enrollment comes from durable GitHub intent and unknown timestamp data fails explicitly', async () => {
  const value = fixture();
  assert.equal(await value.api.enrollment(1), ENROLLED);
  for (const request of [null, undefined, {}, { enabledAt: 'unknown' }, { enabledAt: 2026 }]) {
    value.github.graphql = async () => ({ repository: { pullRequest: { autoMergeRequest: request } } });
    if (request === null) assert.equal(await value.api.enrollment(1), null);
    else await assert.rejects(value.api.enrollment(1), /enrollment timestamp/);
  }
  value.github.graphql = async () => ({ repository: { pullRequest: null } });
  await assert.rejects(value.api.enrollment(1), /PR is unavailable/);
});

test('state updates are linear, compare the observed parent and never force-update refs', async () => {
  const value = fixture();
  const loaded = await value.api.load();
  loaded.blocked.push({ number: 2, head: HEAD, enrollment: ENROLLED, reason: 'Synthetic failure.' });
  await value.api.save(loaded);
  const update = value.calls.find(call => call[0] === 'updateRef')[1];
  assert.equal(update.force, false);
  assert.equal(update.ref, `heads/${STATE_BRANCH}`);
  assert.deepEqual(value.calls.find(call => call[0] === 'createCommit')[1].parents, [OTHER]);
  assert.deepEqual(value.calls.find(call => call[0] === 'createTree')[1].tree.map(item => item.path), ['queue.json']);
  assert.equal(value.api.commit, 'newcommit');
  const conflict = fixture();
  await conflict.api.load();
  conflict.responses.getRef = () => ({ object: { sha: HEAD } });
  await assert.rejects(conflict.api.save(loaded), /outside the controller/);
  assert.equal(conflict.calls.some(call => call[0] === 'updateRef'), false);
});

const unreadableBlob = (sha, status = 422, response = true) => Object.assign(
  new Error(`tree.sha ${sha} is not a valid blob - https://docs.github.com/rest/git/trees#create-a-tree`),
  { status, ...(response ? { response: { data: { message: `tree.sha ${sha} is not a valid blob` } } } : {}) });

function rejectingTree(value, failures) {
  const waits = [];
  value.api.wait = async milliseconds => { waits.push(milliseconds); };
  let attempts = 0;
  value.responses.createTree = args => {
    attempts++;
    const failure = failures(attempts, args);
    if (failure) throw failure;
    return { sha: 'tree' };
  };
  return waits;
}

test('a newly created state blob briefly rejected by createTree is retried with bounded logged backoff', async () => {
  const blob = '1'.repeat(40);
  for (const response of [true, false]) {
    const value = fixture({ createBlob: () => ({ sha: blob }) });
    const loaded = await value.api.load();
    loaded.active = null;
    const waits = rejectingTree(value, attempt => attempt <= 2 ? unreadableBlob(blob, 422, response) : null);
    await value.api.save(loaded);
    const trees = value.calls.filter(call => call[0] === 'createTree').map(call => call[1]);
    assert.equal(trees.length, 3);
    for (const tree of trees) assert.deepEqual(tree, trees[0]);
    assert.deepEqual(waits, [1000, 2000]);
    assert.deepEqual(value.calls.filter(call => call[0] === 'warning').map(call => call[1]), [1, 2].map(retry =>
      `Queue state tree rejected new blob ${blob} as not yet valid (HTTP 422); retry ${retry} of 3 after ${retry * 1000} ms.`));
    assert.equal(value.calls.filter(call => call[0] === 'createBlob').length, 1);
    assert.equal(value.calls.filter(call => call[0] === 'createCommit').length, 1);
    assert.equal(value.calls.find(call => call[0] === 'updateRef')[1].force, false);
    assert.equal(value.api.commit, 'newcommit');
  }
});

test('a newly created release-record blob briefly rejected by createTree is retried in the same atomic tree', async () => {
  const tip = { delivery: 'independent-v1', sha: BASE, tree: HEAD, base: OTHER, combined: HEAD,
    ticket: TICKET, validation: { run: 42, attempt: 1, source: HEAD, workflow: OTHER,
      inventory: BASE, schema: 'windows-12-delivery-v1' } };
  const queue = { version: 2, profile: 'batch-v1', active: null, blocked: [],
    completedTip: tip, deliveryProfile: 'independent-v1', singletonRetries: [] };
  const [stateBlob, releaseBlob] = ['1'.repeat(40), '2'.repeat(40)];
  const record = `${JSON.stringify(require('./delivery.cjs').releaseRecord(tip))}\n`;
  const value = fixture({
    createBlob: ({ content }) => ({ sha: content === record ? releaseBlob : stateBlob }),
    getContent: ({ path }) => {
      if (path === 'queue.json') return workflowContent(JSON.stringify(queue));
      throw error(404);
    } });
  const loaded = await value.api.load();
  loaded.completedTip.qualificationRequested = true;
  const waits = rejectingTree(value, attempt => attempt === 1 ? unreadableBlob(releaseBlob) : null);
  await value.api.save(loaded);
  const trees = value.calls.filter(call => call[0] === 'createTree').map(call => call[1]);
  assert.equal(trees.length, 2);
  assert.deepEqual(trees[1], trees[0]);
  assert.deepEqual(trees[1].tree.map(entry => [entry.path, entry.sha]),
    [['queue.json', stateBlob], [`releases/${BASE}.json`, releaseBlob]]);
  assert.equal(trees[1].base_tree, OTHER);
  assert.deepEqual(waits, [1000]);
  assert.equal(value.calls.filter(call => call[0] === 'createCommit').length, 1);
});

test('exhausted or unrelated createTree rejections fail closed without committing or moving queue state', async () => {
  const blob = '1'.repeat(40);
  const foreign = '3'.repeat(40);
  for (const [name, failure, expectedWaits] of [
    ['exhausted', () => unreadableBlob(blob), [1000, 2000, 4000]],
    ['foreign blob', () => unreadableBlob(foreign), []],
    ['other status', () => unreadableBlob(blob, 500), []],
    ['other 422', () => Object.assign(new Error('base_tree is not a valid tree'),
      { status: 422, response: { data: { message: 'base_tree is not a valid tree' } } }), []],
    ['unprefixed message', () => Object.assign(new Error(`invalid tree.sha ${blob} is not a valid blob`),
      { status: 422 }), []],
    ['missing message', () => Object.assign(new Error(), { status: 422, message: undefined }), []],
  ]) {
    const value = fixture({ createBlob: () => ({ sha: blob }) });
    const loaded = await value.api.load();
    const { commit, serialized } = value.api;
    loaded.active = null;
    const thrown = failure();
    const waits = rejectingTree(value, () => thrown);
    await assert.rejects(value.api.save(loaded), rejected => rejected === thrown, name);
    assert.deepEqual(waits, expectedWaits, name);
    assert.equal(value.calls.filter(call => call[0] === 'createTree').length, expectedWaits.length + 1, name);
    assert.equal(value.calls.filter(call => call[0] === 'warning').length, expectedWaits.length, name);
    assert.ok(!value.calls.some(call => ['createCommit', 'updateRef', 'createRef'].includes(call[0])), name);
    assert.equal(value.api.commit, commit, name);
    assert.equal(value.api.serialized, serialized, name);
  }
});

const missingCommit = (status = 422, message = 'Object does not exist') => Object.assign(
  new Error(`${message} - https://docs.github.com/rest/git/refs#update-a-reference`),
  { status, response: { data: { message } } });

function lagging(value, name, failures) {
  const waits = [];
  value.api.wait = async milliseconds => { waits.push(milliseconds); };
  let attempts = 0;
  value.responses[name] = () => {
    attempts++;
    const failure = failures(attempts);
    if (failure) throw failure;
    return {};
  };
  return waits;
}

const stateRefReads = value => value.calls.filter(call => call[0] === 'getRef'
  && call[1].ref === `heads/${STATE_BRANCH}`).length;

test('a newly created state commit briefly missing to the ref API is retried after re-checking the observed parent', async () => {
  const value = fixture();
  const loaded = await value.api.load();
  loaded.active = null;
  const reads = stateRefReads(value);
  const waits = lagging(value, 'updateRef', attempt => attempt <= 2 ? missingCommit() : null);
  await value.api.save(loaded);
  const updates = value.calls.filter(call => call[0] === 'updateRef').map(call => call[1]);
  assert.equal(updates.length, 3);
  for (const update of updates) {
    assert.deepEqual(update, { owner: 'owner', repo: 'repo', ref: `heads/${STATE_BRANCH}`, sha: 'newcommit', force: false });
  }
  assert.equal(stateRefReads(value) - reads, 3, 'every attempt re-reads the observed parent first');
  assert.deepEqual(value.calls.filter(call => ['getRef', 'updateRef'].includes(call[0])).slice(-6).map(call => call[0]),
    ['getRef', 'updateRef', 'getRef', 'updateRef', 'getRef', 'updateRef']);
  assert.deepEqual(waits, [1000, 2000]);
  assert.deepEqual(value.calls.filter(call => call[0] === 'warning').map(call => call[1]), [1, 2].map(retry =>
    `Queue state ref rejected new commit newcommit as missing (HTTP 422); retry ${retry} of 3 after ${retry * 1000} ms.`));
  assert.equal(value.calls.filter(call => call[0] === 'createCommit').length, 1);
  assert.equal(value.api.commit, 'newcommit');

  const first = fixture({ getRef: ({ ref }) => {
    if (ref === `heads/${STATE_BRANCH}`) throw error(404);
    return { object: { sha: BASE } };
  } });
  const created = lagging(first, 'createRef', attempt => attempt === 1 ? missingCommit() : null);
  await first.api.save(state());
  assert.equal(first.calls.filter(call => call[0] === 'createRef').length, 2);
  assert.equal(stateRefReads(first), 1, 'the retry confirms the state ref is still absent');
  assert.deepEqual(created, [1000]);
  assert.equal(first.api.commit, 'newcommit');
});

test('a state ref that moves while a missing new commit is retried fails closed without another write', async () => {
  const value = fixture();
  const loaded = await value.api.load();
  const { commit, serialized } = value.api;
  loaded.active = null;
  const waits = lagging(value, 'updateRef', () => missingCommit());
  const original = value.responses.getRef;
  let reads = 0;
  value.responses.getRef = args => {
    if (args.ref === `heads/${STATE_BRANCH}` && ++reads === 2) return { object: { sha: HEAD } };
    return original(args);
  };
  await assert.rejects(value.api.save(loaded), /outside the controller/);
  assert.equal(value.calls.filter(call => call[0] === 'updateRef').length, 1);
  assert.deepEqual(waits, [1000]);
  assert.equal(value.api.commit, commit);
  assert.equal(value.api.serialized, serialized);

  const first = fixture({ getRef: ({ ref }) => ({ object: { sha: ref === 'heads/main' ? BASE : HEAD } }) });
  const created = lagging(first, 'createRef', () => missingCommit());
  await assert.rejects(first.api.save(state()), /outside the controller/);
  assert.equal(first.calls.filter(call => call[0] === 'createRef').length, 1);
  assert.deepEqual(created, [1000]);
  assert.equal(first.api.commit, null);
  for (const status of [403, 500]) {
    const unreadable = fixture({ getRef: ({ ref }) => {
      if (ref === `heads/${STATE_BRANCH}`) throw error(status);
      return { object: { sha: BASE } };
    } });
    lagging(unreadable, 'createRef', () => missingCommit());
    await assert.rejects(unreadable.api.save(state()), new RegExp(`HTTP ${status}`));
    assert.equal(unreadable.calls.filter(call => call[0] === 'createRef').length, 1);
  }
});

test('exhausted or unrelated state ref rejections rethrow the original error with state unchanged', async () => {
  for (const [name, failure, expectedWaits] of [
    ['exhausted', () => missingCommit(), [1000, 2000, 4000]],
    ['not fast forward', () => missingCommit(422, 'Update is not a fast forward'), []],
    ['other status', () => missingCommit(500), []],
    ['unanchored message', () => missingCommit(422, 'Base object does not exist'), []],
    ['missing message', () => Object.assign(new Error(), { status: 422, message: undefined }), []],
  ]) {
    const value = fixture();
    const loaded = await value.api.load();
    const { commit, serialized } = value.api;
    loaded.active = null;
    const thrown = failure();
    const waits = lagging(value, 'updateRef', () => thrown);
    await assert.rejects(value.api.save(loaded), rejected => rejected === thrown, name);
    assert.deepEqual(waits, expectedWaits, name);
    assert.equal(value.calls.filter(call => call[0] === 'updateRef').length, expectedWaits.length + 1, name);
    assert.equal(value.calls.filter(call => call[0] === 'warning').length, expectedWaits.length, name);
    assert.ok(value.calls.filter(call => call[0] === 'updateRef').every(call => call[1].force === false), name);
    assert.equal(value.api.commit, commit, name);
    assert.equal(value.api.serialized, serialized, name);
  }
  const first = fixture({ getRef: ({ ref }) => {
    if (ref === `heads/${STATE_BRANCH}`) throw error(404);
    return { object: { sha: BASE } };
  } });
  const thrown = missingCommit();
  const waits = lagging(first, 'createRef', () => thrown);
  await assert.rejects(first.api.save(state()), rejected => rejected === thrown);
  assert.deepEqual(waits, [1000, 2000, 4000]);
  assert.equal(first.api.commit, null);
});

test('unchanged state does not create an idle checkpoint on every scheduled reconciliation', async () => {
  const value = fixture();
  const loaded = await value.api.load();
  await value.api.save(loaded);
  assert.equal(value.calls.some(call => call[0] === 'createCommit'), false);
});

test('reviewed recovery commit metadata preserves the existing linear state update mechanism', async () => {
  const value = fixture();
  const loaded = await value.api.load();
  loaded.active = null;
  await value.api.save(loaded, 'ci: reviewed recovery\n\nAdministrator: operator\nTicket: synthetic');
  assert.equal(value.calls.find(call => call[0] === 'createCommit')[1].message,
    'ci: reviewed recovery\n\nAdministrator: operator\nTicket: synthetic');
  assert.equal(value.calls.find(call => call[0] === 'updateRef')[1].force, false);
});

test('recovery actor authority is read live and fails closed on missing, mismatched or unavailable metadata', async () => {
  for (const permission of ['admin', 'maintain', 'write', 'read', 'none']) {
    const value = fixture({ getCollaboratorPermissionLevel: () => ({ permission, user: { login: 'Operator' } }) });
    assert.equal(await value.api.administrator('operator'), permission === 'admin');
    assert.deepEqual(value.calls.at(-1)[1], { owner: 'owner', repo: 'repo', username: 'operator' });
  }
  for (const data of [{}, { permission: 'admin' }, { permission: 'admin', user: { login: 'other' } },
    { permission: 'unknown', user: { login: 'operator' } }]) {
    await assert.rejects(fixture({ getCollaboratorPermissionLevel: () => data }).api.administrator('operator'),
      /authority/);
  }
  for (const actor of ['', undefined, 'queue[bot]', '../operator']) {
    await assert.rejects(fixture().api.administrator(actor), /actor/);
  }
  for (const status of [401, 403, 404, 500]) {
    await assert.rejects(fixture({ getCollaboratorPermissionLevel: () => { throw error(status); } })
      .api.administrator('operator'), /HTTP/);
  }
});

test('deferred wake is requested only when no wake is pending and uses the exact workflow on main', async () => {
  const listing = runs => () => ({ total_count: runs.length, workflow_runs: runs.map((status, id) => ({ id, status })) });
  for (const [label, runs, requested] of [
    ['none', [], true],
    ['completed or already waking', ['completed', 'in_progress', 'completed'], true],
    ['waiting on its timer', ['waiting'], false],
    ['queued', ['completed', 'queued'], false],
    ['pending behind the concurrency group', ['in_progress', 'pending'], false],
    ['requested', ['requested'], false],
    ['unknown status', ['action_required'], false],
  ]) {
    const value = fixture({ listWorkflowRuns: listing(runs) });
    assert.equal(await value.api.requestDeferredWake(), requested, label);
    assert.deepEqual(value.calls.filter(call => call[0] === 'listWorkflowRuns').map(call => call[1]),
      [{ owner: 'owner', repo: 'repo', workflow_id: 'merge-queue-deferred-wake.yml', per_page: 20 }], label);
    assert.deepEqual(value.calls.filter(call => call[0] === 'createWorkflowDispatch').map(call => call[1]),
      requested ? [{ owner: 'owner', repo: 'repo', workflow_id: 'merge-queue-deferred-wake.yml', ref: 'main' }] : [], label);
  }
  for (const response of [() => ({}), () => ({ workflow_runs: null }), () => { throw error(403); }]) {
    const value = fixture({ listWorkflowRuns: response });
    await assert.rejects(value.api.requestDeferredWake());
    assert.ok(!value.calls.some(call => call[0] === 'createWorkflowDispatch'));
  }
  const denied = fixture({ listWorkflowRuns: listing([]), createWorkflowDispatch: () => { throw error(403); } });
  await assert.rejects(denied.api.requestDeferredWake(), /HTTP 403/);
});

test('cancellation races accept only an independently observed terminal run', async () => {
  const value = fixture({ cancelWorkflowRun: () => { throw error(409); } });
  await value.api.cancel(9);
  assert.equal(value.calls.at(-1)[0], 'warning');
  await assert.rejects(fixture({ cancelWorkflowRun: () => { throw error(409); },
    getWorkflowRun: () => ({ status: 'in_progress' }) }).api.cancel(9));
  await assert.rejects(fixture({ cancelWorkflowRun: () => { throw error(403); } }).api.cancel(9));
});

test('first state commit is isolated from main and does not create an executable workflow', async () => {
  const value = fixture();
  await value.api.save(state());
  assert.deepEqual(value.calls.find(call => call[0] === 'createCommit')[1].parents, []);
  assert.equal(value.calls.find(call => call[0] === 'createRef')[1].ref, `refs/heads/${STATE_BRANCH}`);
});

test('check issuance, dispatch and merge use exact repository and source identities', async () => {
  const value = fixture();
  assert.equal(await value.api.createCheck(candidate(), GATE), 77);
  await value.api.finishCheck(77, 'failure', 'Stale source.');
  await value.api.dispatch(candidate());
  await value.api.updateBranch(candidate());
  await value.api.merge(candidate());
  const check = value.calls.find(call => call[0] === 'create')[1];
  assert.equal(check.head_sha, HEAD);
  assert.equal(check.external_id, TICKET);
  assert.equal(check.status, 'in_progress');
  const dispatch = value.calls.find(call => call[0] === 'createWorkflowDispatch')[1];
  assert.equal(dispatch.ref, 'main');
  assert.equal(dispatch.workflow_id, 'ci.yml');
  assert.equal(dispatch.inputs.queue_base, BASE);
  assert.equal(dispatch.inputs.queue_head, HEAD);
  const merge = value.calls.find(call => call[0] === 'merge')[1];
  assert.equal(merge.sha, HEAD);
  assert.equal(merge.merge_method, 'squash');
  assert.equal(value.calls.find(call => call[0] === 'updateBranch')[1].expected_head_sha, HEAD);
  await assert.rejects(fixture({ create: () => ({ id: 77, app: { id: 99 } }) }).api.createCheck(candidate(), GATE));
});

test('expected protected merge refusals are explicit, infrastructure failures are not hidden', async () => {
  for (const status of [405, 409]) {
    const value = fixture({ merge: () => { throw error(status); } });
    assert.deepEqual(await value.api.merge(candidate()), { merged: false });
    assert.equal(value.calls.at(-1)[0], 'warning');
  }
  await assert.rejects(fixture({ merge: () => { throw error(500); } }).api.merge(candidate()));
});

test('continuation wakes only the trusted controller on main without candidate inputs', async () => {
  const value = fixture();
  await value.api.wake();
  assert.deepEqual(value.calls, [['createWorkflowDispatch',
    { owner: 'owner', repo: 'repo', workflow_id: 'merge-queue.yml', ref: 'main' }]]);
  for (const status of [403, 500]) {
    await assert.rejects(fixture({ createWorkflowDispatch: () => { throw error(status); } }).api.wake());
  }
});

test('candidate admission requires trusted main, the exact ticket and still-current head/base', async () => {
  assert.equal(await admit({ github: fixture().github, context, inputs: inputs() }), HEAD);
  for (const changed of [{ eventName: 'pull_request' }, { ref: 'refs/heads/topic' }, { sha: OTHER }]) {
    await assert.rejects(admit({ github: fixture().github, context: { ...context, ...changed }, inputs: inputs() }));
  }
  for (const changed of [{ queue_pr: '01' }, { queue_pr: 'x' }, { queue_head: OTHER },
    { queue_head: 'main' }, { queue_base: OTHER }, { queue_ticket: 'untrusted' }]) {
    await assert.rejects(admit({ github: fixture().github, context, inputs: { ...inputs(), ...changed } }));
  }
  for (const overrides of [
    { getRef: () => ({ object: { sha: OTHER } }) },
    { get: () => ({ ...pr(), head: { sha: OTHER, repo: { full_name: 'owner/repo' } } }) },
    { get: () => ({ ...pr(), auto_merge: null }) },
    { compareCommits: () => ({ status: 'diverged' }) },
    { getContent: () => ({ type: 'file', encoding: 'base64',
      content: Buffer.from(JSON.stringify({ ...state(), active: null })).toString('base64') }) },
  ]) {
    await assert.rejects(admit({ github: fixture(overrides).github, context, inputs: inputs() }));
  }
});

test('paginated run and job lookups cannot accidentally select an unrelated workflow', async () => {
  const value = fixture({
    list: () => [pr()], listWorkflowRuns: () => ({ total_count: 1, workflow_runs: [{ id: 1 }] }),
    listJobsForWorkflowRunAttempt: () => ({ total_count: 1, jobs: [{ id: 2 }] }),
  });
  assert.equal((await value.api.pulls()).length, 1);
  assert.deepEqual(await value.api.runs(candidate()), [{ id: 1 }]);
  assert.deepEqual(await value.api.jobs(1), [{ id: 2 }]);
  assert.equal(value.calls.find(call => call[0] === 'listWorkflowRuns')[1].workflow_id, 'ci.yml');
  assert.deepEqual(value.calls.find(call => call[0] === 'listJobsForWorkflowRunAttempt')[1],
    { owner: 'owner', repo: 'repo', run_id: 1, attempt_number: 1, per_page: 100 });
  assert.equal(await value.api.reviewReady(1), true);
  for (const decision of ['APPROVED', 'REVIEW_REQUIRED', 'CHANGES_REQUESTED']) {
    value.github.graphql = async () => ({ repository: { pullRequest: { reviewDecision: decision } } });
    assert.equal(await value.api.reviewReady(1), decision === 'APPROVED');
  }
  value.github.graphql = async () => ({});
  await assert.rejects(value.api.reviewReady(1));
});

test('normalized pagination preserves empty and multiple workflow run and job records', async () => {
  for (const records of [[], [{ id: 1 }, { id: 2 }], [{ id: 1 }, { id: 1 }]]) {
    const value = fixture({
      listWorkflowRuns: () => ({ total_count: records.length, workflow_runs: records }),
      listJobsForWorkflowRunAttempt: () => ({ total_count: records.length, jobs: records }),
    });
    assert.deepEqual(await value.api.runs(candidate()), records);
    assert.deepEqual(await value.api.jobs(1), records);
  }
});

test('job observations pin the workflow attempt and reject unknown attempts or incomplete page counts', async () => {
  const value = fixture({ listJobsForWorkflowRunAttempt: () => ({ total_count: 1, jobs: [{ id: 2 }] }) });
  assert.deepEqual(await value.api.jobs(9, 2), [{ id: 2 }]);
  assert.equal(value.calls.find(call => call[0] === 'listJobsForWorkflowRunAttempt')[1].attempt_number, 2);
  for (const attempt of [0, -1, null, '1', 1.5]) {
    await assert.rejects(value.api.jobs(9, attempt), /Unknown candidate job attempt/);
  }
  for (const total_count of [undefined, null, -1, '1', 0, 2]) {
    const incomplete = fixture({ listJobsForWorkflowRunAttempt: () => ({ total_count, jobs: [{ id: 2 }] }) });
    await assert.rejects(incomplete.api.jobs(9), /candidate job pagination/);
  }
});

test('job pagination joins every normalized page and propagates later-page API or authentication errors', async () => {
  for (const scenario of ['complete', 'partial', 'changed-count', '401', '403', '404', '429', '500']) {
    const value = fixture();
    value.github.paginate = async (method, args, transform) => {
      assert.equal(method, value.github.rest.actions.listJobsForWorkflowRunAttempt);
      assert.equal(args.run_id, 9);
      assert.equal(args.attempt_number, 1);
      const first = [{ id: 1 }];
      first.total_count = 2;
      const records = [...transform({ data: first })];
      if (scenario === 'partial') return records;
      if (/^\d+$/.test(scenario)) throw error(Number(scenario));
      const second = [{ id: 2 }];
      second.total_count = scenario === 'changed-count' ? 3 : 2;
      return [...records, ...transform({ data: second })];
    };
    if (scenario === 'complete') assert.deepEqual(await value.api.jobs(9), [{ id: 1 }, { id: 2 }]);
    else await assert.rejects(value.api.jobs(9), /pagination|HTTP/);
    assert.equal(value.calls.some(call => ['update', 'merge', 'createWorkflowDispatch'].includes(call[0])), false);
  }
  for (const status of [401, 403, 404, 429, 500]) {
    const value = fixture({ listJobsForWorkflowRunAttempt: () => { throw error(status); } });
    await assert.rejects(value.api.jobs(9), new RegExp(`HTTP ${status}`));
  }
});

test('workflow inventory reads and validates exact source bytes, never main, candidate code or event fields', async () => {
  const value = fixture({ getContent: () => workflowContent() });
  assert.deepEqual(await value.api.expectedJobs(BASE), WINDOWS_12_JOBS);
  assert.deepEqual(value.calls, [['getContent', { owner: 'owner', repo: 'repo',
    ref: BASE, path: '.github/workflows/ci.yml' }]]);
  for (const source of [null, undefined, 'main', HEAD.toUpperCase(), 'topic']) {
    await assert.rejects(value.api.expectedJobs(source), /workflow source/);
  }
  assert.equal(value.calls.length, 1);
});

test('admission rejection retirement authenticates an exact historical workflow blob, not its schema marker alone', async () => {
  const source = fs.readFileSync(path.join(__dirname, 'fixtures', 'ci-97e22a8f.yml'), 'utf8')
    .replaceAll('\r\n', '\n');
  assert.equal(workflowContent(source).sha, '97e22a8f88bcdc9bbaef32cf9e7200dd6e5c43cd');
  const run = { id: 9, run_attempt: 1, head_sha: BASE, head_branch: 'main', event: 'workflow_dispatch',
    status: 'completed', conclusion: 'failure' };
  const jobs = REJECTED_ADMISSION_JOBS.map((name, index) => ({ id: index + 1, name, run_id: 9,
    run_attempt: 1, head_sha: BASE, status: 'completed',
    conclusion: name === 'Admit CI execution' ? 'failure' : 'skipped' }));
  const value = fixture({ getContent: () => workflowContent(source) });
  assert.equal(await value.api.rejectedAdmission(BASE, run, jobs), true);
  assert.equal(await value.api.rejectedAdmission(OTHER, run, jobs), false);
  assert.equal(value.calls.length, 1);
  assert.equal(value.calls[0][1].ref, BASE);
  for (const text of [source + '\n# changed execution contract\n', '# merge-queue-job-schema: windows-12-v1\n',
    'name: CI\n', '# merge-queue-job-schema: future-v2\n']) {
    assert.equal(await fixture({ getContent: () => workflowContent(text) }).api.rejectedAdmission(BASE, run, jobs), false);
  }
  for (const response of [{ ...workflowContent(source), sha: OTHER }, { ...workflowContent(source), encoding: 'utf-8' }]) {
    assert.equal(await fixture({ getContent: () => response }).api.rejectedAdmission(BASE, run, jobs), false);
  }
  assert.equal(await fixture({ getContent: () => { throw error(404); } }).api.rejectedAdmission(BASE, run, jobs), false);
  for (const status of [401, 403, 429, 500]) {
    await assert.rejects(fixture({ getContent: () => { throw error(status); } }).api.rejectedAdmission(BASE, run, jobs), /HTTP/);
  }
  assert.equal(await value.api.rejectedAdmission(BASE, { ...run, run_attempt: 2 }, jobs), false);
  assert.equal(value.calls.some(call => ['update', 'merge', 'createWorkflowDispatch'].includes(call[0])), false);
});

test('preflight rejection retirement authenticates the exact reviewed workflow bytes and failed-version job plan', async () => {
  const source = fs.readFileSync(path.join(__dirname, 'fixtures', 'ci-c7517372.yml'), 'utf8')
    .replaceAll('\r\n', '\n');
  assert.equal(workflowContent(source).sha, 'c75173721c4131cf29d45482ea2edb92934070f1');
  const run = { id: 9, run_attempt: 1, head_sha: BASE, head_branch: 'main', event: 'workflow_dispatch',
    status: 'completed', conclusion: 'failure' };
  const jobs = REJECTED_ADMISSION_JOBS.map((name, index) => ({ id: index + 1, name, run_id: 9,
    run_attempt: 1, head_sha: BASE, status: 'completed',
    conclusion: name === 'Admit CI execution' ? 'success' : name === 'Resolve build version' ? 'failure' : 'skipped' }));
  const value = fixture({ getContent: () => workflowContent(source) });
  assert.equal(await value.api.rejectedAdmission(BASE, run, jobs), true);
  assert.equal(await value.api.rejectedAdmission(OTHER, run, jobs), false);
  for (const text of [source + '\n# changed fanout authority\n', '# merge-queue-job-schema: windows-12-v1\n',
    fs.readFileSync(path.join(__dirname, 'fixtures', 'ci-97e22a8f.yml'), 'utf8').replaceAll('\r\n', '\n')]) {
    assert.equal(await fixture({ getContent: () => workflowContent(text) }).api.rejectedAdmission(BASE, run, jobs), false);
  }
  for (const response of [{ ...workflowContent(source), sha: OTHER },
    { ...workflowContent(source), encoding: 'utf-8' }]) {
    assert.equal(await fixture({ getContent: () => response }).api.rejectedAdmission(BASE, run, jobs), false);
  }
  for (const status of [401, 403, 429, 500]) {
    await assert.rejects(fixture({ getContent: () => { throw error(status); } }).api.rejectedAdmission(BASE, run, jobs), /HTTP/);
  }
  assert.equal(value.calls.some(call => ['merge', 'createWorkflowDispatch', 'updateRef'].includes(call[0])), false);
});

test('real schema-declared and historical protected workflows resolve their complete producer inventories', async () => {
  const source = fs.readFileSync(path.join(__dirname, '..', '..', '.github', 'workflows', 'ci.yml'), 'utf8')
    .replaceAll('\r\n', '\n');
  const unversioned = fs.readFileSync(path.join(__dirname, 'fixtures', 'ci-native-fixture-timing.yml'), 'utf8')
    .replaceAll('\r\n', '\n');
  assert.equal(workflowContent(unversioned).sha, 'd3db4c610d08468c508f09e63b10f7c6568b82ea');
  for (const [workflow, inventory] of [[source, source.includes('# merge-queue-job-schema: parallel-pr-v1')
    ? PARALLEL_PR_JOBS : source.includes('# merge-queue-job-schema: unit-pr-v1')
      ? UNIT_PR_JOBS : DELIVERY_JOBS], [unversioned, WINDOWS_12_JOBS]]) {
    const value = fixture({ getContent: () => workflowContent(workflow) });
    assert.deepEqual(await value.api.expectedJobs(BASE), inventory);
    assert.deepEqual(value.calls, [['getContent', { owner: 'owner', repo: 'repo',
      ref: BASE, path: '.github/workflows/ci.yml' }]]);
  }
});

test('removing the schema or modifying a predecessor does not authorize an unknown workflow blob', async () => {
  const source = fs.readFileSync(path.join(__dirname, '..', '..', '.github', 'workflows', 'ci.yml'), 'utf8')
    .replaceAll('\r\n', '\n');
  const predecessor = fs.readFileSync(path.join(__dirname, 'fixtures', 'ci-native-fixture-timing.yml'), 'utf8')
    .replaceAll('\r\n', '\n');
  for (const workflow of [source.replace(/^# merge-queue-job-schema: (?:windows-12-v1|unit-pr-v1|parallel-pr-v1)\n/m, ''),
    `${predecessor}\n# Unrecognized revision\n`]) {
    const value = fixture({ getContent: () => workflowContent(workflow) });
    assert.equal(await value.api.expectedJobs(BASE), null);
    assert.deepEqual(value.calls.filter(call => call[0] === 'getContent'),
      [['getContent', { owner: 'owner', repo: 'repo', ref: BASE, path: '.github/workflows/ci.yml' }]]);
    assert.equal(value.calls.filter(call => call[0] === 'warning').length, 1);
    assert.match(value.calls.at(-1)[1], /physical quiescence is unknown/);
    assert.equal(value.calls.some(call => ['update', 'merge', 'createWorkflowDispatch'].includes(call[0])), false);
  }
});

test('missing, unknown or malformed workflow source explicitly denies a quiescence inventory', async () => {
  for (const response of [null, {}, { type: 'dir' }, { ...workflowContent(), encoding: 'utf-8' },
    { ...workflowContent(), sha: undefined }, { ...workflowContent(), content: undefined },
    { ...workflowContent(), content: '' }, { ...workflowContent(), content: 'not base64' },
    { ...workflowContent(), sha: OTHER }, workflowContent('name: CI\n'),
    workflowContent('# merge-queue-job-schema: future-v2\n'),
    workflowContent('# merge-queue-job-schema: windows-12-v1\n# merge-queue-job-schema: windows-12-v1\n'),
    workflowContent('# merge-queue-job-schema: unit-pr-v1\n'),
    workflowContent(`${UNIT_PR_SOURCE}# merge-queue-job-schema: windows-12-v1\n`),
    workflowContent(`${UNIT_PR_SOURCE}# merge-queue-job-schema: unit-pr-v1\n`),
    workflowContent(`${UNIT_PR_SOURCE}# merge-queue-delivery-schema: independent-v1\n`),
    workflowContent(UNIT_PR_SOURCE.replace('independent-v1', 'future-v1')),
    workflowContent('# merge-queue-job-schema: parallel-pr-v1\n'),
    workflowContent(`${PARALLEL_PR_SOURCE}# merge-queue-job-schema: parallel-pr-v1\n`),
    workflowContent(`${PARALLEL_PR_SOURCE}# merge-queue-job-schema: unit-pr-v1\n`),
    workflowContent(`${PARALLEL_PR_SOURCE}# merge-queue-job-schema: windows-12-v1\n`),
    workflowContent(`${PARALLEL_PR_SOURCE}# merge-queue-delivery-schema: independent-v1\n`),
    workflowContent(PARALLEL_PR_SOURCE.replace('independent-v1', 'future-v1')),
    workflowContent(` ${PARALLEL_PR_SOURCE}`)]) {
    const value = fixture({ getContent: () => response });
    // A null API response is normalized to an empty object by this existing fake.
    assert.equal(await value.api.expectedJobs(BASE), null);
    assert.equal(await value.api.trustedInventory(BASE), null);
    assert.equal(await value.api.workflowInventory(BASE), null);
    assert.equal(value.calls.filter(call => call[0] === 'warning').length, 3);
    assert.match(value.calls.at(-1)[1], /physical quiescence is unknown/);
    assert.equal(value.calls.some(call => ['update', 'merge', 'createWorkflowDispatch'].includes(call[0])), false);
  }
  const missing = fixture({ getContent: () => { throw error(404); } });
  assert.equal(await missing.api.expectedJobs(BASE), null);
  assert.match(missing.calls.at(-1)[1], /source is unavailable/);
  for (const status of [401, 403, 429, 500]) {
    const value = fixture({ getContent: () => { throw error(status); } });
    await assert.rejects(value.api.expectedJobs(BASE), new RegExp(`HTTP ${status}`));
    assert.equal(value.calls.length, 1);
  }
});

test('run observations require complete consistent pages and never accept API errors as an empty listing', async () => {
  for (const scenario of ['complete', 'partial', 'changed-count', '401', '403', '404', '429', '500']) {
    const value = fixture();
    value.github.paginate = async (method, args, transform) => {
      assert.equal(method, value.github.rest.actions.listWorkflowRuns);
      assert.equal(args.workflow_id, 'ci.yml');
      assert.equal(args.event, 'workflow_dispatch');
      assert.equal(args.branch, 'main');
      const first = Object.assign([{ id: 1 }], { total_count: 2 });
      const records = [...transform({ data: first })];
      if (scenario === 'partial') return records;
      if (/^\d+$/.test(scenario)) throw error(Number(scenario));
      const second = Object.assign([{ id: 2 }], { total_count: scenario === 'changed-count' ? 3 : 2 });
      return [...records, ...transform({ data: second })];
    };
    if (scenario === 'complete') assert.deepEqual(await value.api.runs(candidate()), [{ id: 1 }, { id: 2 }]);
    else await assert.rejects(value.api.runs(candidate()), /pagination|HTTP/);
  }
  for (const total_count of [undefined, null, -1, '0', 1]) {
    await assert.rejects(fixture({ listWorkflowRuns: () => ({ total_count, workflow_runs: [] }) })
      .api.runs(candidate()), /candidate run pagination/);
  }
});

test('a late recovered ticket cannot admit expensive candidate work after its reservation is removed or replaced', async () => {
  for (const active of [null, { ...candidate(), ticket: 'ffffffff-ffff-ffff-ffff-ffffffffffff' }]) {
    const value = fixture({ getContent: () => ({ type: 'file', encoding: 'base64',
      content: Buffer.from(JSON.stringify({ ...state(), active })).toString('base64') }) });
    await assert.rejects(admit({ github: value.github, context, inputs: inputs() }), /stale or was not admitted/);
    assert.equal(value.calls.some(call => ['get', 'compareCommits', 'createWorkflowDispatch'].includes(call[0])), false);
  }
});

test('decision logs and warnings appear in both the console and awaited Actions summary', async () => {
  for (const result of ['idle', 'dispatched', 'blocked-publication', 'failed']) {
    const value = fixture();
    const summaryCalls = [];
    let written = false;
    const summary = {};
    for (const name of ['addHeading', 'addTable', 'addCodeBlock', 'addRaw']) {
      summary[name] = (...args) => { summaryCalls.push([name, ...args]); return summary; };
    }
    summary.write = async () => {
      await Promise.resolve();
      written = true;
    };
    value.core.summary = summary;
    value.api.info('PR #1: skipped; required reviews are not satisfied.');
    value.api.notice('Candidate dispatch has no observable run; lane held.');
    await value.api.summarize(result);
    assert.equal(written, true);
    assert.deepEqual(value.calls, [
      ['info', 'PR #1: skipped; required reviews are not satisfied.'],
      ['warning', 'Candidate dispatch has no observable run; lane held.'],
    ]);
    assert.deepEqual(summaryCalls.find(call => call[0] === 'addTable')[1][1],
      ['owner/repo', 'workflow_dispatch', result]);
    assert.deepEqual(summaryCalls.find(call => call[0] === 'addCodeBlock').slice(1), [
      'PR #1: skipped; required reviews are not satisfied.\nWarning: Candidate dispatch has no observable run; lane held.',
      'text',
    ]);
    assert.equal(summaryCalls.find(call => call[0] === 'addRaw')[1].includes('no successful admission outcome'),
      result === 'failed');
  }
});

test('summary write failures propagate rather than claiming a persisted report', async () => {
  const value = fixture();
  const summary = {};
  for (const name of ['addHeading', 'addTable', 'addCodeBlock', 'addRaw']) summary[name] = () => summary;
  summary.write = async () => { throw new Error('Summary unavailable'); };
  value.core.summary = summary;
  await assert.rejects(value.api.summarize('idle'), /Summary unavailable/);
});
