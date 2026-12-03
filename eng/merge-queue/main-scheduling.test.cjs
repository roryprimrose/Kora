const { test } = require('node:test');
const assert = require('node:assert/strict');
const { mainBuildProfile, validateHourlyState, observeAttempts, admitScheduled, dispatchHourly } = require('./main-scheduling.cjs');

const sha = n => n.toString(16).repeat(40);
const BASE = sha(1);
const SOURCE = sha(2);
const NEXT = sha(3);
const TREE = sha(4);
const REVISION = sha(10);
const MAIN = sha(15);
const ACTIVATED = '2026-11-05T00:00:00.000Z';
const CREATED = '2026-11-05T01:05:00.000Z';
const repository = 'owner/Kora';
const clone = value => structuredClone(value);

function state() {
  return { mainBuildProfile: 'hourly-v1', hourlyMain: {
    baseline: { source: BASE, tree: TREE, qualification: { run: 1, job: 2, source: BASE } },
    activated: ACTIVATED,
  } };
}

function run(id = 100, source = SOURCE, created = CREATED, extra = {}) {
  return { id, head_sha: source, created_at: created, run_attempt: 1, head_branch: 'main',
    event: 'schedule', display_title: 'CI main', path: '.github/workflows/ci.yml',
    repository: { full_name: repository }, head_repository: { full_name: repository },
    status: 'completed', conclusion: 'success', ...extra };
}

function version(value, extra = {}) {
  return { id: value.id + 1000, run_id: value.id, run_attempt: 1, head_sha: value.head_sha,
    name: 'Resolve build version', status: 'completed', conclusion: 'success', ...extra };
}

function record(source) {
  return { schema: 'completed-source-v1', source, tree: TREE,
    ticket: '01234567-89ab-cdef-0123-456789abcdef', base: sha(5), combined: sha(6),
    validation: { run: 10, attempt: 1, source: sha(6), workflow: sha(5),
      inventory: sha(7), schema: 'unit-pr-v1' } };
}

function fixture(current = run(), history = []) {
  const calls = { pages: [], jobs: [], releases: [], reachable: [], attempts: [], messages: [] };
  const runs = [...history, current];
  const jobs = new Map(runs.map(value => [value.id, [version(value)]]));
  const originals = new Map();
  const records = new Map([BASE, SOURCE, NEXT].map(source => [source, record(source)]));
  const api = {
    commit: REVISION, repo: { owner: 'owner', repo: 'Kora' }, repository,
    github: { rest: { actions: {
      listWorkflowRuns() {},
      async getWorkflowRun(params) {
        assert.deepEqual(params, { ...api.repo, run_id: current.id });
        return { data: clone(current) };
      },
      async getWorkflowRunAttempt(params) {
        calls.attempts.push(params);
        assert.equal(params.attempt_number, 1);
        assert.ok(originals.has(params.run_id), 'Missing exact first-attempt fixture.');
        return { data: clone(originals.get(params.run_id)) };
      },
    } } },
    async completePages(endpoint, params, label) {
      assert.equal(endpoint, api.github.rest.actions.listWorkflowRuns);
      assert.equal(params.workflow_id, 'ci.yml');
      assert.equal(params.branch, 'main');
      assert.equal(label, 'hourly main run');
      assert.equal(Object.keys(params).length, 3);
      calls.pages.push(params);
      return clone(runs);
    },
    async jobs(id, attempt) {
      assert.equal(attempt, 1);
      calls.jobs.push(id);
      assert.ok(jobs.has(id), 'Missing exact run jobs fixture.');
      return clone(jobs.get(id));
    },
    async releaseSource(source, revision) {
      assert.equal(revision, REVISION);
      calls.releases.push(source);
      assert.ok(records.has(source), 'Missing immutable source fixture.');
      return clone(records.get(source));
    },
    async main() { return MAIN; },
    async containsBase(source, main) {
      assert.equal(main, MAIN);
      calls.reachable.push(source);
      return true;
    },
    info(message) { calls.messages.push(message); },
  };
  return { api, calls, runs, jobs, originals, records, state: state(),
    context: { eventName: 'schedule', ref: 'refs/heads/main',
      sha: current.head_sha, runId: current.id, runAttempt: 1 } };
}

function attempted(value) {
  return { run: value.id, source: value.head_sha, created: new Date(value.created_at).toISOString(),
    event: value.event };
}

test('only absent/empty repository values select per-merge; unknown modes fail closed', () => {
  assert.equal(mainBuildProfile(), 'per-merge');
  assert.equal(mainBuildProfile(''), 'per-merge');
  assert.equal(mainBuildProfile('hourly-v1'), 'hourly-v1');
  for (const value of ['per-merge', 'hourly', ' hourly-v1', 'HOURLY-V1', null, false, 1, {}])
    assert.throws(() => mainBuildProfile(value), /Unknown main build profile/);
});

test('durable hourly state is optional, canonical, and separate from parent transition validation', () => {
  assert.deepEqual(validateHourlyState({}), {});
  const value = state();
  value.mainSchedulingTransition = { validatedByParent: true };
  assert.equal(validateHourlyState(value), value);
  value.hourlyMain.lastAttempt = attempted(run());
  value.hourlyMain.observedThrough = { run: 100, created: CREATED };
  assert.equal(validateHourlyState(value), value);
  for (const invalid of [null, [], { hourlyMain: value.hourlyMain },
    { mainBuildProfile: '' }, { mainBuildProfile: 'per-merge' }, { mainBuildProfile: 'future' },
    { mainBuildProfile: 'hourly-v1' }])
    assert.throws(() => validateHourlyState(invalid));
});

test('baseline, qualification, activation, attempt and cursor malformed values are rejected', () => {
  const changes = [
    value => { value.hourlyMain = []; },
    value => { value.hourlyMain.extra = true; },
    value => { value.hourlyMain.activated = '2026-11-05T00:00:00Z'; },
    value => { value.hourlyMain.activated = '2026-02-30T00:00:00.000Z'; },
    value => { value.hourlyMain.baseline.source = [BASE]; },
    value => { value.hourlyMain.baseline.tree = ''; },
    value => { value.hourlyMain.baseline.qualification.source = SOURCE; },
    value => { value.hourlyMain.baseline.qualification.run = 0; },
    value => { value.hourlyMain.baseline.qualification.job = 1.5; },
    value => { value.hourlyMain.baseline.qualification = null; },
    value => { value.hourlyMain.lastAttempt = { ...attempted(run()), event: 'push' }; },
    value => { value.hourlyMain.lastAttempt = { ...attempted(run()), run: '100' }; },
    value => { value.hourlyMain.lastAttempt = { ...attempted(run()), source: 'unknown' }; },
    value => { value.hourlyMain.lastAttempt = { ...attempted(run()), created: '2026-11-04T23:59:59.000Z' }; },
    value => { value.hourlyMain.lastAttempt = { ...attempted(run()), job: 1 }; },
    value => { value.hourlyMain.observedThrough = { run: -1, created: CREATED }; },
    value => { value.hourlyMain.observedThrough = { run: 1, created: '2026-11-05T01:05:00Z' }; },
    value => { value.hourlyMain.observedThrough = { run: 1, created: '2026-11-04T00:00:00.000Z' }; },
    value => {
      value.hourlyMain.lastAttempt = attempted(run());
      value.hourlyMain.observedThrough = { run: 100, created: ACTIVATED };
    },
  ];
  for (const change of changes) {
    const value = state();
    change(value);
    assert.throws(() => validateHourlyState(value), change.toString());
  }
});

test('per-merge observations do no work, but scheduled admission requires durable hourly activation', async () => {
  assert.equal(await observeAttempts({}, {}), false);
  const value = fixture();
  await assert.rejects(admitScheduled(value.api, value.context, {}), /active hourly profile/);
});

test('qualified baseline and last actually attempted source suppress unchanged main', async () => {
  for (const baseline of [true, false]) {
    const value = fixture(run(100, baseline ? BASE : SOURCE));
    if (!baseline) value.state.hourlyMain.lastAttempt = attempted(run(90, SOURCE, ACTIVATED));
    assert.equal(await admitScheduled(value.api, value.context, value.state), false);
    assert.deepEqual(value.calls.releases, [value.context.sha]);
    assert.deepEqual(value.calls.reachable, [value.context.sha]);
    assert.equal(value.calls.pages.length, 0);
    assert.match(value.calls.messages[0], baseline ? /qualified-baseline/ : /unchanged-source/);
  }
});

test('a changed trusted trigger snapshot is admitted read-only even when main advanced afterwards', async () => {
  const value = fixture();
  const before = clone(value.state);
  assert.equal(await admitScheduled(value.api, value.context, value.state), true);
  assert.deepEqual(value.state, before);
  assert.deepEqual(value.calls.jobs, []);
  assert.match(value.calls.messages[0], /changed-source/);
});

test('ready administrator hold suppresses work without interpreting transition metadata', async () => {
  const value = fixture();
  value.state.mainSchedulingTransition = { phase: 'ready' };
  assert.equal(await admitScheduled(value.api, value.context, value.state), false);
  assert.match(value.calls.messages[0], /administrator-hold/);
});

test('actual attempts throttle their UTC trigger slot, not a rolling launch-time hour', async () => {
  const prior = run(90, NEXT, '2026-11-05T01:00:00.000Z');
  const value = fixture();
  value.state.hourlyMain.lastAttempt = attempted(prior);
  assert.equal(await admitScheduled(value.api, value.context, value.state), false);
  const nextHour = fixture(run(101, SOURCE, '2026-11-05T02:00:00.000Z'));
  nextHour.state.hourlyMain.lastAttempt = attempted(run(90, NEXT, '2026-11-05T01:59:59.999Z'));
  assert.equal(await admitScheduled(nextHour.api, nextHour.context, nextHour.state), true);
});

test('newer actual work suppresses delayed older snapshots', async () => {
  const value = fixture();
  value.state.hourlyMain.lastAttempt = attempted(run(101, NEXT, '2026-11-05T02:00:00.000Z'));
  assert.equal(await admitScheduled(value.api, value.context, value.state), false);
  assert.match(value.calls.messages[0], /newer-attempt/);
});

test('context, reruns, wrong source/ref/event and real run identity mismatches fail closed', async () => {
  for (const change of [
    { eventName: 'workflow_dispatch' }, { eventName: 'push' }, { ref: 'refs/tags/v1' },
    { ref: 'refs/heads/feature' }, { sha: NEXT }, { sha: [SOURCE] }, { runId: 99 },
    { runAttempt: 2 }, { runAttempt: '1' },
  ]) {
    const value = fixture();
    await assert.rejects(admitScheduled(value.api, { ...value.context, ...change }, value.state));
  }
  for (const change of [
    { id: 99 }, { run_attempt: 2 }, { head_sha: NEXT }, { event: 'workflow_dispatch' },
    { head_branch: 'other' }, { path: '.github/workflows/other.yml' }, { display_title: 'CI candidate' },
    { repository: { full_name: 'foreign/Kora' } }, { head_repository: { full_name: 'foreign/Kora' } },
    { created_at: '2026-11-04T23:00:00Z' }, { status: 'unknown' }, { conclusion: null },
  ]) {
    const actual = run(100, SOURCE, CREATED, change);
    const value = fixture(actual);
    value.context.runId = 100;
    value.context.sha = SOURCE;
    value.api.github.rest.actions.getWorkflowRun = async () => ({ data: actual });
    await assert.rejects(admitScheduled(value.api, value.context, value.state), JSON.stringify(change));
  }
});

test('invalid pinned state/repository, unavailable main or unreachable source never authorizes work', async () => {
  for (const change of [
    api => { api.commit = null; },
    api => { api.commit = [REVISION]; },
    api => { api.repository = 'foreign/Kora'; },
    api => { api.main = async () => null; },
    api => { api.containsBase = async () => false; },
    api => { api.containsBase = async () => undefined; },
  ]) {
    const value = fixture();
    change(value.api);
    await assert.rejects(admitScheduled(value.api, value.context, value.state));
  }
});

test('immutable release proof is required even for baseline/no-change suppression', async () => {
  for (const source of [BASE, SOURCE]) {
    for (const change of [{ source: NEXT }, { schema: 'unknown' }, { tree: '' },
      { validation: { run: 1, attempt: 2 } }]) {
      const value = fixture(run(100, source));
      Object.assign(value.records.get(source), change);
      await assert.rejects(admitScheduled(value.api, value.context, value.state));
    }
  }
  const value = fixture(run(100, BASE));
  value.records.get(BASE).tree = NEXT;
  await assert.rejects(admitScheduled(value.api, value.context, value.state), /baseline tree changed/);
});

test('full failure/cancellation and queued/started version jobs count as attempts, not qualifications', async () => {
  for (const outcome of ['failure', 'cancelled', 'timed_out', 'success']) {
    const current = run(100, SOURCE, CREATED, { conclusion: outcome });
    const value = fixture(current);
    value.jobs.set(100, [version(current, { conclusion: outcome })]);
    const baseline = clone(value.state.hourlyMain.baseline);
    assert.equal(await observeAttempts(value.api, value.state), true);
    assert.deepEqual(value.state.hourlyMain.lastAttempt, attempted(current));
    assert.deepEqual(value.state.hourlyMain.baseline, baseline);
    assert.deepEqual(value.state.hourlyMain.observedThrough, { run: 100, created: CREATED });
    assert.equal(await observeAttempts(value.api, value.state), false);
    assert.equal(await admitScheduled(value.api, value.context, value.state), false);
  }
  for (const status of ['queued', 'in_progress']) {
    const current = run(100, SOURCE, CREATED, { status, conclusion: null });
    const value = fixture(current);
    value.jobs.set(100, [version(current, { status, conclusion: null })]);
    assert.equal(await observeAttempts(value.api, value.state), true);
    assert.equal(value.state.hourlyMain.lastAttempt.source, SOURCE);
  }
});

test('skipped version jobs are definitive no-work; missing/waiting jobs are not attempts or cursor progress', async () => {
  for (const status of ['skipped', 'missing', 'waiting']) {
    const current = run();
    const value = fixture(current);
    value.jobs.set(100, status === 'missing' ? [] : [version(current,
      status === 'skipped' ? { conclusion: 'skipped' } : { status: 'waiting', conclusion: null })]);
    assert.equal(await observeAttempts(value.api, value.state), status === 'skipped');
    assert.equal(value.state.hourlyMain.lastAttempt, undefined);
    assert.equal(Boolean(value.state.hourlyMain.observedThrough), status === 'skipped');
    assert.equal(value.calls.releases.length, 0);
  }
});

test('candidate, comparison, push, and preactivation runs do not establish main attempts', async () => {
  const current = run(100, SOURCE, CREATED, { display_title: 'CI candidate 42' });
  const history = [
    run(90, NEXT, CREATED, { display_title: 'CI portable comparison' }),
    run(91, NEXT, CREATED, { event: 'push' }),
    run(92, NEXT, '2026-11-04T23:59:59Z'),
  ];
  const value = fixture(current, history);
  assert.equal(await observeAttempts(value.api, value.state), false);
  assert.deepEqual(value.calls.jobs, []);
});

test('observation is chronological, newest attempt wins, cursor never passes an unresolved earlier run', async () => {
  const first = run(90, SOURCE, '2026-11-05T00:01:00Z');
  const missing = run(91, SOURCE, '2026-11-05T00:02:00Z');
  const last = run(100, NEXT, CREATED);
  const value = fixture(last, [missing, first]);
  value.jobs.set(91, []);
  assert.equal(await observeAttempts(value.api, value.state), true);
  assert.deepEqual(value.state.hourlyMain.lastAttempt, attempted(last));
  assert.deepEqual(value.state.hourlyMain.observedThrough, { run: 90, created: attempted(first).created });
  assert.deepEqual(value.calls.jobs, [90, 91, 100]);
  value.calls.jobs.length = 0;
  value.jobs.set(91, [version(missing, { conclusion: 'skipped' })]);
  assert.equal(await observeAttempts(value.api, value.state), true);
  assert.deepEqual(value.calls.jobs, [91, 100]);
  assert.deepEqual(value.state.hourlyMain.observedThrough, { run: 100, created: CREATED });
  assert.equal(value.calls.pages[1].created, '>=2026-11-05T00:01:00.000Z');
});

test('same-timestamp runs use run IDs, and a pending first run holds back all cursor progress', async () => {
  const current = run(100, SOURCE, CREATED);
  const earlier = run(90, NEXT, CREATED);
  const value = fixture(current, [earlier]);
  value.jobs.set(90, []);
  assert.equal(await observeAttempts(value.api, value.state), true);
  assert.equal(value.state.hourlyMain.lastAttempt.run, 100);
  assert.equal(value.state.hourlyMain.observedThrough, undefined);
  value.jobs.set(90, [version(earlier)]);
  assert.equal(await observeAttempts(value.api, value.state), true);
  assert.equal(value.state.hourlyMain.lastAttempt.run, 100);
  assert.equal(value.state.hourlyMain.observedThrough.run, 100);
});

test('older observations never replace newer recorded attempts, including reordered JSON keys', async () => {
  const value = fixture();
  value.state.hourlyMain.lastAttempt = {
    event: 'schedule', created: CREATED, source: SOURCE, run: 100,
  };
  assert.equal(await observeAttempts(value.api, value.state), true);
  assert.equal(value.state.hourlyMain.lastAttempt.run, 100);
  assert.equal(await observeAttempts(value.api, value.state), false);
});

test('earlier full attempts discovered beyond the cursor suppress same source and same-slot duplicates', async () => {
  for (const [source, created] of [
    [SOURCE, '2026-11-05T00:55:00Z'], [NEXT, '2026-11-05T01:01:00Z'],
  ]) {
    for (const event of ['schedule', 'workflow_dispatch']) {
      const earlier = run(90, source, created, { event, conclusion: 'failure' });
      const value = fixture(run(), [earlier]);
      value.jobs.set(90, [version(earlier, { conclusion: 'failure' })]);
      assert.equal(await admitScheduled(value.api, value.context, value.state), false);
      assert.equal(value.state.hourlyMain.lastAttempt, undefined);
    }
  }
});

test('skipped earlier schedules do not consume a slot; an earlier different source in a prior slot permits work', async () => {
  const earlier = run(90, SOURCE, CREATED);
  const value = fixture(run(), [earlier]);
  value.jobs.set(90, [version(earlier, { conclusion: 'skipped' })]);
  assert.equal(await admitScheduled(value.api, value.context, value.state), true);
  const previousHour = fixture(run(), [run(90, NEXT, '2026-11-05T00:59:59Z')]);
  assert.equal(await admitScheduled(previousHour.api, previousHour.context, previousHour.state), true);
});

test('earlier missing metadata blocks a same-slot or same-source queued duplicate without counting work', async () => {
  for (const [source, created] of [
    [NEXT, '2026-11-05T01:01:00Z'], [SOURCE, '2026-11-05T00:59:59Z'],
  ]) {
    const earlier = run(90, source, created, { status: 'queued', conclusion: null });
    const value = fixture(run(), [earlier]);
    value.jobs.set(90, []);
    assert.equal(await admitScheduled(value.api, value.context, value.state), false);
    assert.equal(value.state.hourlyMain.lastAttempt, undefined);
    assert.match(value.calls.messages[0], /earlier-run-unresolved/);
  }
});

test('concurrent-ish schedules elect the earlier trigger; a later actual attempt prevents duplicate work', async () => {
  const earlier = run(90, SOURCE, CREATED, { status: 'in_progress', conclusion: null });
  const later = run(100, SOURCE, CREATED, { status: 'queued', conclusion: null });
  const first = fixture(earlier, [later]);
  first.jobs.set(90, []);
  first.jobs.set(100, []);
  assert.equal(await admitScheduled(first.api, first.context, first.state), true);
  const second = fixture(later, [earlier]);
  second.jobs.set(90, []);
  second.jobs.set(100, []);
  assert.equal(await admitScheduled(second.api, second.context, second.state), false);
  first.jobs.set(100, [version(later, { status: 'queued', conclusion: null })]);
  assert.equal(await admitScheduled(first.api, first.context, first.state), false);
});

test('history reruns resolve exact immutable first-attempt metadata, never rerun job evidence', async () => {
  const original = run(90, SOURCE, '2026-11-05T00:55:00Z', { conclusion: 'failure' });
  const rerun = { ...original, run_attempt: 2, conclusion: 'success' };
  const value = fixture(run(), [rerun]);
  value.originals.set(90, original);
  value.jobs.set(90, [version(original, { conclusion: 'failure' })]);
  assert.equal(await admitScheduled(value.api, value.context, value.state), false);
  assert.equal(value.calls.attempts.length, 1);
  for (const change of [{ run_attempt: 2 }, { head_sha: NEXT }, { id: 91 },
    { created_at: CREATED }, { head_repository: { full_name: 'foreign/Kora' } }]) {
    value.originals.set(90, { ...original, ...change });
    await assert.rejects(admitScheduled(value.api, value.context, value.state));
  }
});

test('observation handles full failed first attempts even when a rerun is now listed', async () => {
  const current = run(100, SOURCE, CREATED, { run_attempt: 3 });
  const value = fixture(current);
  const original = { ...current, run_attempt: 1, conclusion: 'failure' };
  value.originals.set(100, original);
  value.jobs.set(100, [version(original, { conclusion: 'failure' })]);
  assert.equal(await observeAttempts(value.api, value.state), true);
  assert.deepEqual(value.state.hourlyMain.lastAttempt, attempted(original));
});

test('foreign/malformed API run metadata and duplicate run identities never advance state', async () => {
  for (const change of [
    { id: 0 }, { run_attempt: undefined }, { run_attempt: 0 }, { head_sha: '' }, { head_sha: [SOURCE] },
    { event: undefined }, { display_title: undefined }, { head_branch: 'other' },
    { repository: undefined }, { head_repository: { full_name: 'foreign/Kora' } },
    { path: undefined }, { created_at: 'tomorrow' }, { created_at: '2026-02-30T00:00:00Z' },
    { status: undefined }, { conclusion: 'unknown' },
  ]) {
    const value = fixture(run(100, SOURCE, CREATED, change));
    const before = clone(value.state);
    await assert.rejects(observeAttempts(value.api, value.state), JSON.stringify(change));
    assert.deepEqual(value.state, before);
  }
  const value = fixture(run(), [run()]);
  await assert.rejects(observeAttempts(value.api, value.state), /duplicate/);
});

test('job uniqueness, exact run/source/attempt and known statuses are required', async () => {
  for (const change of [
    { id: 0 }, { run_id: 99 }, { run_attempt: undefined }, { run_attempt: 2 },
    { head_sha: NEXT }, { name: undefined }, { status: 'unknown' },
    { conclusion: null }, { status: 'queued', conclusion: 'success' },
  ]) {
    const current = run();
    const value = fixture(current);
    value.jobs.set(100, [version(current, change)]);
    await assert.rejects(observeAttempts(value.api, value.state), JSON.stringify(change));
  }
  for (const duplicateName of [true, false]) {
    const current = run();
    const value = fixture(current);
    value.jobs.set(100, [version(current), version(current,
      duplicateName ? { id: 9999 } : { name: 'Other job' })]);
    await assert.rejects(observeAttempts(value.api, value.state), /Duplicate|duplicate/);
  }
});

test('cursor and recorded attempt immutable identities cannot silently change', async () => {
  const value = fixture();
  value.state.hourlyMain.observedThrough = { run: 100, created: ACTIVATED };
  await assert.rejects(observeAttempts(value.api, value.state), /cursor run identity changed/);
  delete value.state.hourlyMain.observedThrough;
  value.state.hourlyMain.lastAttempt = attempted(run(100, NEXT));
  await assert.rejects(observeAttempts(value.api, value.state), /recorded attempt identity changed/);
});

test('permission failures and incomplete pagination propagate, never becoming no-change success', async () => {
  for (const operation of ['get', 'pages', 'jobs', 'release', 'main', 'reachable', 'attempt']) {
    const earlier = run(90, NEXT, CREATED, { run_attempt: operation === 'attempt' ? 2 : 1 });
    const value = fixture(run(), [earlier]);
    const denied = async () => { const error = new Error('Forbidden'); error.status = 403; throw error; };
    if (operation === 'get') value.api.github.rest.actions.getWorkflowRun = denied;
    if (operation === 'pages') value.api.completePages = denied;
    if (operation === 'jobs') value.api.jobs = denied;
    if (operation === 'release') value.api.releaseSource = denied;
    if (operation === 'main') value.api.main = denied;
    if (operation === 'reachable') value.api.containsBase = denied;
    if (operation === 'attempt') value.api.github.rest.actions.getWorkflowRunAttempt = denied;
    const before = clone(value.state);
    await assert.rejects(admitScheduled(value.api, value.context, value.state), /Forbidden/);
    assert.deepEqual(value.state, before);
  }
  const value = fixture();
  value.api.completePages = async () => { throw new Error('Incomplete or inconsistent hourly main run pagination.'); };
  await assert.rejects(observeAttempts(value.api, value.state), /pagination/);
});

test('observation commits no partial mutations when a later source proof read fails', async () => {
  const value = fixture(run(100, NEXT), [run(90, SOURCE, ACTIVATED)]);
  const before = clone(value.state);
  value.records.delete(NEXT);
  await assert.rejects(observeAttempts(value.api, value.state), /Missing immutable source fixture/);
  assert.deepEqual(value.state, before);
  assert.deepEqual(value.calls.jobs, [90, 100]);
});

test('complete observations have no arbitrary run cap and queries stay cursor-bounded and inclusive', async () => {
  const history = Array.from({ length: 130 }, (_, index) =>
    run(index + 10, SOURCE, new Date(Date.parse(ACTIVATED) + index * 1000).toISOString()));
  const value = fixture(run(1000, NEXT, CREATED), history.reverse());
  assert.equal(await observeAttempts(value.api, value.state), true);
  assert.equal(value.calls.jobs.length, 131);
  assert.equal(value.state.hourlyMain.lastAttempt.run, 1000);
  assert.equal(value.calls.pages[0].created, `>=${ACTIVATED}`);
  assert.equal(await observeAttempts(value.api, value.state), false);
  assert.equal(value.calls.jobs.length, 131);
  assert.equal(value.calls.pages[1].created, `>=${CREATED}`);
});

function controllerFixture() {
  const value = fixture();
  value.state.active = null;
  value.state.completedTip = { sha: SOURCE, tree: TREE, delivery: 'independent-v1' };
  value.saved = [];
  value.dispatched = [];
  value.createdRuns = new Map();
  value.api.main = async () => value.state.completedTip.sha;
  value.api.containsBase = async (source, main) => {
    assert.equal(source, main);
    return true;
  };
  value.api.notice = message => value.calls.messages.push(message);
  value.save = async () => {
    validateHourlyState(value.state);
    value.saved.push(clone(value.state));
  };
  value.api.dispatchHourlyMain = async tip => {
    assert.equal(value.saved.at(-1).hourlyMain.lastDispatch.run, undefined);
    assert.equal(value.saved.at(-1).hourlyMain.lastDispatch.source, tip.sha);
    const id = 500 + value.dispatched.length;
    value.dispatched.push(clone(tip));
    value.createdRuns.set(id, run(id, tip.sha, value.state.hourlyMain.lastDispatch.requested,
      { event: 'workflow_dispatch' }));
    return id;
  };
  value.api.github.rest.actions.getWorkflowRun = async ({ run_id }) => {
    assert.ok(value.createdRuns.has(run_id));
    return { data: clone(value.createdRuns.get(run_id)) };
  };
  value.wakes = 0;
  value.api.requestDeferredWake = async () => {
    value.wakes++;
    return true;
  };
  return value;
}

// Records the dispatched run's observed creation, which the next reconciliation would otherwise save first.
const observed = value => {
  const dispatch = value.state.hourlyMain.lastDispatch;
  if (dispatch) dispatch.created = dispatch.requested;
};
const wakeMessages = value => value.calls.messages.filter(message => message.includes('deferred controller wake'));

test('spacing-only suppression of a changed completed tip requests one deferred wake without saving state', async () => {
  for (const [label, prepare, now] of [
    ['rolling sixty minutes', value => dispatchHourly(value.api, value.state, new Date(CREATED), value.save),
      '2026-11-05T02:04:59.999Z'],
    ['same hour slot', value => dispatchHourly(value.api, value.state, new Date('2026-11-05T01:00:00.000Z'), value.save),
      '2026-11-05T01:59:59.999Z'],
    ['recent activation', value => { value.state.hourlyMain.activated = '2026-11-05T00:30:00.000Z'; },
      '2026-11-05T01:29:59.999Z'],
  ]) {
    const value = controllerFixture();
    await prepare(value);
    observed(value);
    value.state.completedTip.sha = NEXT;
    const saves = value.saved.length;
    const before = clone(value.state);
    assert.equal(await dispatchHourly(value.api, value.state, new Date(now), value.save), false, label);
    assert.equal(value.wakes, 1, label);
    assert.deepEqual(wakeMessages(value), [`Hourly main spacing deferred source ${NEXT}; requested one deferred controller wake.`], label);
    assert.equal(value.saved.length, saves, label);
    assert.deepEqual(value.state, before, label);
    assert.equal(value.dispatched.length, label === 'recent activation' ? 0 : 1, label);
  }
});

test('a pending deferred wake is reported once per reconciliation and never replaced by a second request', async () => {
  const value = controllerFixture();
  await dispatchHourly(value.api, value.state, new Date(CREATED), value.save);
  value.state.completedTip.sha = NEXT;
  value.api.requestDeferredWake = async () => {
    value.wakes++;
    return false;
  };
  for (const now of ['2026-11-05T01:30:00.000Z', '2026-11-05T02:00:00.000Z']) {
    assert.equal(await dispatchHourly(value.api, value.state, new Date(now), value.save), false);
  }
  assert.equal(value.wakes, 2);
  assert.deepEqual(wakeMessages(value), Array(2).fill(`Hourly main spacing deferred source ${NEXT}; a deferred controller wake is already pending.`));
  assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T02:05:00.000Z'), value.save), true);
  assert.equal(value.wakes, 2, 'an eligible dispatch needs no wake');
  assert.equal(value.dispatched.length, 2);
});

test('no deferred wake is requested for ineligible, unchanged, unresolved, held or already dispatched main', async () => {
  for (const [label, change] of [
    ['unchanged source', () => {}],
    ['baseline source', value => { value.state.completedTip.sha = BASE; }],
    ['main ahead of completed tip', value => { value.state.completedTip.sha = NEXT; value.api.main = async () => MAIN; }],
    ['non-independent tip', value => { value.state.completedTip.sha = NEXT; value.state.completedTip.delivery = 'per-merge'; }],
    ['active candidate', value => { value.state.completedTip.sha = NEXT; value.state.active = { existingOwner: true }; }],
    ['administrator hold', value => { value.state.completedTip.sha = NEXT; value.state.mainSchedulingTransition = { phase: 'ready' }; }],
    ['unresolved dispatch', value => { value.state.completedTip.sha = NEXT; delete value.state.hourlyMain.lastDispatch.run; }],
  ]) {
    const value = controllerFixture();
    await dispatchHourly(value.api, value.state, new Date(CREATED), value.save);
    change(value);
    assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T01:30:00.000Z'), value.save), false, label);
    assert.equal(value.wakes, 0, label);
    assert.deepEqual(wakeMessages(value), [], label);
  }
  const dispatched = controllerFixture();
  assert.equal(await dispatchHourly(dispatched.api, dispatched.state, new Date(CREATED), dispatched.save), true);
  assert.equal(dispatched.wakes, 0);
});

test('deferred wake read or dispatch failures are reported and never block reconciliation', async () => {
  for (const [label, fail] of [
    ['dispatch denied', value => { value.api.requestDeferredWake = async () => { value.wakes++; throw Object.assign(new Error('Forbidden'), { status: 403 }); }; }],
    ['listing unavailable', value => { value.api.requestDeferredWake = async () => { value.wakes++; throw new Error('Unknown deferred wake run listing.'); }; }],
    ['main unavailable', value => { value.api.main = async () => { throw Object.assign(new Error('Unavailable'), { status: 503 }); }; }],
  ]) {
    const value = controllerFixture();
    await dispatchHourly(value.api, value.state, new Date(CREATED), value.save);
    observed(value);
    value.state.completedTip.sha = NEXT;
    const saves = value.saved.length;
    fail(value);
    assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T01:30:00.000Z'), value.save), false, label);
    assert.equal(value.saved.length, saves, label);
    assert.equal(value.dispatched.length, 1, label);
    const status = label === 'dispatch denied' ? 'HTTP 403' : label === 'main unavailable' ? 'HTTP 503' : 'request failed';
    assert.deepEqual(value.calls.messages.filter(message => message.startsWith('Deferred hourly wake')),
      [`Deferred hourly wake was not requested (${status}); event and timer wakeups remain.`], label);
  }
});

test('controller dispatch persists source/hour intent before the API write and exact run identity after it', async () => {
  const value = controllerFixture();
  assert.equal(await dispatchHourly(value.api, value.state, new Date(CREATED), value.save), true);
  assert.equal(value.saved.length, 2);
  assert.equal(value.saved[0].hourlyMain.lastDispatch.run, undefined);
  assert.equal(value.saved[1].hourlyMain.lastDispatch.run, 500);
  assert.equal(value.dispatched.length, 1);
  assert.equal(await dispatchHourly(value.api, value.state, new Date(CREATED), value.save), false);
  assert.equal(value.state.hourlyMain.lastDispatch.created, CREATED);
  assert.equal(value.dispatched.length, 1);
});

test('controller enforces rolling sixty minutes as well as hour slots and never repeats unchanged source', async () => {
  const value = controllerFixture();
  await dispatchHourly(value.api, value.state, new Date(CREATED), value.save);
  value.state.completedTip.sha = NEXT;
  assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T02:04:59.999Z'), value.save), false);
  assert.equal(value.dispatched.length, 1);
  assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T02:05:00.000Z'), value.save), true);
  assert.equal(value.dispatched.length, 2);
  assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T04:05:00.000Z'), value.save), false);
  assert.equal(value.dispatched.length, 2);
});

test('controller skips baseline, recent activation, active candidates and prepared administrator boundaries', async () => {
  for (const change of [
    value => { value.state.completedTip.sha = BASE; },
    value => { value.state.hourlyMain.activated = '2026-11-05T01:00:00.000Z'; },
    value => { value.state.active = { existingOwner: true }; },
    value => { value.state.mainSchedulingTransition = { phase: 'ready' }; },
  ]) {
    const value = controllerFixture();
    change(value);
    assert.equal(await dispatchHourly(value.api, value.state, new Date(CREATED), value.save), false);
    assert.equal(value.dispatched.length, 0);
  }
});

test('failed or ambiguous controller dispatch retains its receipt and never replays even for a later source', async () => {
  for (const failure of ['network', 'identity']) {
    const value = controllerFixture();
    let writes = 0;
    value.api.dispatchHourlyMain = async () => {
      writes++;
      if (failure === 'network') throw new Error('Ambiguous dispatch transport failure');
      return 0;
    };
    await assert.rejects(dispatchHourly(value.api, value.state, new Date(CREATED), value.save));
    assert.equal(value.saved.length, 1);
    assert.equal(value.state.hourlyMain.lastDispatch.run, undefined);
    value.state.completedTip.sha = NEXT;
    assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T04:05:00.000Z'), value.save), false);
    assert.equal(writes, 1);
    assert.match(value.calls.messages.at(-1), /unresolved.*No dispatch is replayed/);
  }
});

test('checkpoint failures cannot dispatch before intent or replay a request whose run ID was not saved', async () => {
  for (const failedSave of [1, 2]) {
    const value = controllerFixture();
    const save = value.save;
    let saves = 0;
    value.save = async () => {
      if (++saves === failedSave) throw new Error('Checkpoint write failed');
      await save();
    };
    await assert.rejects(dispatchHourly(value.api, value.state, new Date(CREATED), value.save), /Checkpoint/);
    assert.equal(value.dispatched.length, failedSave - 1);
    if (failedSave === 2) {
      value.state = clone(value.saved[0]);
      assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T04:05:00.000Z'), save), false);
      assert.equal(value.dispatched.length, 1);
    }
  }
});

test('controller resolves rerun metadata to the exact first attempt and propagates non-404 read failures', async () => {
  const value = controllerFixture();
  await dispatchHourly(value.api, value.state, new Date(CREATED), value.save);
  const first = clone(value.createdRuns.get(500));
  value.createdRuns.get(500).run_attempt = 2;
  value.api.github.rest.actions.getWorkflowRunAttempt = async params => {
    assert.equal(params.run_id, 500);
    assert.equal(params.attempt_number, 1);
    return { data: first };
  };
  assert.equal(await dispatchHourly(value.api, value.state, new Date(CREATED), value.save), false);
  assert.equal(value.state.hourlyMain.lastDispatch.created, CREATED);
  const denied = controllerFixture();
  await dispatchHourly(denied.api, denied.state, new Date(CREATED), denied.save);
  denied.api.github.rest.actions.getWorkflowRun = async () => { throw Object.assign(new Error('Forbidden'), { status: 403 }); };
  await assert.rejects(dispatchHourly(denied.api, denied.state, new Date(CREATED), denied.save), /Forbidden/);
  assert.equal(denied.dispatched.length, 1);
});

test('unobservable controller run stays pending; wrong source and run identities fail explicitly', async () => {
  for (const failure of ['missing', 'source', 'id', 'event', 'repository', 'old']) {
    const value = controllerFixture();
    await dispatchHourly(value.api, value.state, new Date(CREATED), value.save);
    if (failure === 'missing') {
      value.api.github.rest.actions.getWorkflowRun = async () => { throw Object.assign(new Error('Not yet visible'), { status: 404 }); };
      assert.equal(await dispatchHourly(value.api, value.state, new Date(CREATED), value.save), false);
    } else {
      const actual = value.createdRuns.get(500);
      if (failure === 'source') actual.head_sha = NEXT;
      if (failure === 'id') actual.id++;
      if (failure === 'event') actual.event = 'schedule';
      if (failure === 'repository') actual.repository.full_name = 'foreign/repo';
      if (failure === 'old') actual.created_at = ACTIVATED;
      await assert.rejects(dispatchHourly(value.api, value.state, new Date(CREATED), value.save));
    }
    assert.equal(value.dispatched.length, 1);
  }
});

test('controller rejects stale completed-tip and immutable source evidence before reserving dispatch', async () => {
  for (const change of [
    value => { value.api.main = async () => NEXT; },
    value => { value.state.completedTip.tree = NEXT; },
    value => { value.records.delete(SOURCE); },
    value => { value.api.containsBase = async () => false; },
  ]) {
    const value = controllerFixture();
    change(value);
    await assert.rejects(dispatchHourly(value.api, value.state, new Date(CREATED), value.save));
    assert.equal(value.saved.length, 0);
    assert.equal(value.dispatched.length, 0);
  }
});

test('delayed run creation consumes its actual hour and controller receipts reject malformed fields', async () => {
  const value = controllerFixture();
  await dispatchHourly(value.api, value.state, new Date('2026-11-05T01:59:59.500Z'), value.save);
  value.createdRuns.get(500).created_at = '2026-11-05T02:00:00Z';
  value.state.completedTip.sha = NEXT;
  assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T02:59:59.999Z'), value.save), false);
  assert.equal(await dispatchHourly(value.api, value.state, new Date('2026-11-05T03:00:00.000Z'), value.save), true);
  for (const mutate of [
    receipt => { receipt.slot = 'wrong'; },
    receipt => { receipt.run = 0; },
    receipt => { receipt.source = 'unknown'; },
    receipt => { receipt.created = 'bad-time'; },
  ]) {
    const invalid = clone(value.state);
    mutate(invalid.hourlyMain.lastDispatch);
    assert.throws(() => validateHourlyState(invalid));
  }
});
