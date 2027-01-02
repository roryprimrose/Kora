// Offline workbench samples. Times are relative to opening the study.
const evidenceSamples = (() => {
  const byId = id => document.getElementById(id);
  const filters = document.querySelector('.filters');
  const trigger = filters.querySelector('summary');
  const compact = document.querySelector('.compact-search');
  const search = byId('activity-search');
  const sessionSearch = byId('session-filter');
  const more = byId('more-sessions');
  const from = byId('activity-from');
  const to = byId('activity-to');
  const noApplicationAudit = 'These audit records all belong to sessions. Choose All activity or Session.';
  const levels = ['Any level', 'Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical'];
  const outcomes = ['Any result', 'Requested', 'Succeeded', 'Failed', 'Denied', 'Cancelled', 'Unconfirmed'];
  const periods = { 'Last 15 minutes': 15, 'Last hour': 60, 'Last 24 hours': 1440, Today: null,
    'Last 7 days': 10080, 'Any time': null, Custom: null };
  const symbols = {
    Trace: 'trace', Debug: 'debug', Information: 'information', Warning: 'warn', Error: 'failure', Critical: 'critical',
    Requested: 'clock', Succeeded: 'success', Failed: 'failure', Denied: 'denied', Cancelled: 'cancelled', Unconfirmed: 'unconfirmed'
  };
  const sessions = [
    { name: 'Project notes', group: 'Active' }, { name: 'Release checklist', group: 'Active' },
    { name: 'Workshop', group: 'Done' }, { name: 'Travel plans', group: 'Done' }
  ];
  const opened = Date.now();
  const sample = (age, session, kind, message, text = message) => ({
    time: new Date(opened - age * 60000), session, kind, message, text
  });
  const logs = [
    sample(3, null, 'Warning', 'The selected microphone is disconnected.'),
    sample(6, 0, 'Debug', 'Kora checked the microphone format.'),
    sample(12, 0, 'Error', 'Kora couldn’t start microphone capture.'),
    sample(17, 1, 'Information', 'Kora finished reading the folder.', 'Kora finished reading the folder. Reports'),
    sample(24, 1, 'Trace', 'The folder check started.'),
    sample(44, null, 'Information', 'Kora found two microphones.'),
    sample(115, 2, 'Warning', 'Microphone access is unavailable.'),
    sample(145, null, 'Critical', 'Kora couldn’t open its local storage.'),
    sample(2880, 3, 'Error', 'Kora couldn’t open the selected file.'),
    sample(13000, 0, 'Warning', 'The selected speaker is disconnected.')
  ];
  const audit = [
    sample(2, 0, 'Succeeded', 'The new microphone selection was saved.', 'microphone.selection.save'),
    sample(2.1, 0, 'Requested', 'Kora requested a microphone change.', 'microphone.selection.save'),
    sample(24, 1, 'Denied', 'Access to the selected folder was denied.', 'folder.access'),
    sample(24.1, 1, 'Requested', 'Kora requested access to the selected folder.', 'folder.access'),
    sample(112, 2, 'Cancelled', 'Conversation deletion was cancelled.', 'conversation.delete'),
    sample(184, 0, 'Failed', 'Kora couldn’t save the conversation name.', 'conversation.rename'),
    sample(245, 2, 'Unconfirmed', 'Kora couldn’t confirm whether the file was saved.', 'file.save'),
    sample(2880, 3, 'Succeeded', 'The conversation was archived.', 'conversation.archive'),
    sample(13000, 0, 'Requested', 'Kora requested access to the selected file.', 'file.access')
  ];
  const defaults = {
    logs: { scope: 'All activity', when: 'Last hour', kind: 'Information' },
    audit: { scope: 'All activity', when: 'Last 24 hours', kind: 'Any result' }
  };
  const views = {
    logs: { ...defaults.logs, when: 'Last 24 hours', kind: 'Warning', query: 'microphone', loaded: 3 },
    audit: { ...defaults.audit, query: '', loaded: 3 }
  };
  let view, state, timer;

  function icon(id) {
    const svg = byId('activity-icon').content.firstElementChild.cloneNode(true);
    svg.firstElementChild.setAttribute('href', `#${id}`);
    return svg;
  }

  function mark(kind) {
    const span = document.createElement('span');
    span.className = 'record-kind';
    span.dataset.kind = kind;
    if (symbols[kind]) span.append(icon(symbols[kind]));
    span.append(kind);
    return span;
  }

  function populate(group, field, values, change) {
    group.replaceChildren(...values.map(value => {
      const label = document.createElement('label');
      const input = document.createElement('input');
      input.type = 'radio';
      input.name = group.id;
      input.value = value;
      input.onchange = () => change(value);
      label.append(input, icon('ok'), field === 'kind' ? mark(value) : value);
      return label;
    }));
  }

  function choices(field, values) {
    populate(byId(`activity-${field}`), field, values, value => {
      if (field === 'scope') {
        byId('session-picker').hidden = value !== 'Session';
        if (value === 'Session') return;
      }
      if (field === 'when') {
        byId('custom-period').hidden = value !== 'Custom';
        if (value === 'Custom') return validatePeriod();
      }
      state[field] = value;
      render();
    });
  }

  function listSessions() {
    const query = sessionSearch.value.toLowerCase();
    const options = byId('session-options');
    options.replaceChildren();
    let group;
    sessions.slice(0, state.loaded).forEach(({ name, group: section }, index) => {
      if (!name.toLowerCase().includes(query)) return;
      if (group !== section) {
        group = section;
        const heading = document.createElement('b');
        heading.textContent = `${group} sessions`;
        options.append(heading);
      }
      const button = document.createElement('button');
      button.textContent = name;
      button.setAttribute('aria-pressed', state.scope === 'Session' && state.session === index);
      button.onclick = () => {
        state.scope = 'Session';
        state.session = index;
        render();
        dismiss();
      };
      options.append(button);
    });
    more.hidden = state.loaded === sessions.length;
    byId('session-help').textContent = group ? 'Choose a session to filter records.'
      : more.hidden ? 'No matches. Clear Search sessions.' : 'No matches loaded. Clear Search sessions or load more.';
  }
  sessionSearch.oninput = listSessions;
  more.onclick = () => {
    state.loaded = sessions.length;
    listSessions();
    sessionSearch.focus();
  };

  function uniqueLocalTime(input) {
    const instant = new Date(input.value);
    const localMinute = date => date.getTime() - date.getTimezoneOffset() * 60000;
    if (localMinute(instant) !== input.valueAsNumber) return false;
    // A repeated minute also exists at the later offset after the clocks go back.
    const later = new Date(instant.getTime() + 86400000);
    const difference = later.getTimezoneOffset() - instant.getTimezoneOffset();
    return difference <= 0 || localMinute(new Date(instant.getTime() + difference * 60000)) !== input.valueAsNumber;
  }
  function periodIssue(from, to) {
    return !from.value || !to.value ? 'Choose both local dates and times to update results.'
      : !from.validity.valid || !to.validity.valid ? 'Choose dates between years 1 and 9999.'
      : !uniqueLocalTime(from) || !uniqueLocalTime(to) ? 'Choose a local time that isn’t skipped or repeated when the clocks change.'
      : from.value > to.value ? 'From must be no later than To.' : '';
  }
  function validatePeriod() {
    const issue = periodIssue(from, to);
    byId('period-help').textContent = issue;
    if (issue) return;
    Object.assign(state, { when: 'Custom', from: from.value, to: to.value });
    render();
  }
  from.oninput = to.oninput = validatePeriod;

  function syncFilters() {
    for (const field of Object.keys(defaults[view])) {
      for (const input of byId(`activity-${field}`).querySelectorAll('input')) {
        input.checked = input.value === state[field];
      }
    }
    byId('session-picker').hidden = state.scope !== 'Session';
    sessionSearch.value = '';
    listSessions();
    byId('custom-period').hidden = state.when !== 'Custom';
    from.value = state.from ?? '';
    to.value = state.to ?? '';
    byId('period-help').textContent = '';
  }

  function matches(record, start, end) {
    if (state.scope === 'Application' && record.session !== null) return false;
    if (state.scope === 'Session' && record.session !== state.session) return false;
    if (record.time < start || record.time > end) return false;
    if (view === 'logs' ? levels.indexOf(record.kind) < levels.indexOf(state.kind)
      : state.kind !== 'Any result' && state.kind !== record.kind) return false;
    return record.text.toLowerCase().includes(state.query.toLowerCase());
  }

  const local = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });
  const timestamp = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'medium' });
  // Only these sample pairs represent the same request or operation.
  const requests = [[audit[0], audit[1]], [audit[2], audit[3]]];
  const operations = [[logs[1], logs[2]], [logs[3], logs[4]]];

  function row(record) {
    const item = document.createElement('li');
    const time = document.createElement('time');
    time.dateTime = record.time.toISOString();
    time.textContent = timestamp.format(record.time);
    const context = document.createElement('span');
    context.className = 'meta';
    context.append(time, ' · ', record.chatName ?? sessions[record.session]?.name ?? 'Application');
    const statement = document.createElement('span');
    statement.append(record.message, context);
    item.append(mark(record.kind), statement);
    if (levels.includes(record.kind) || outcomes.includes(record.kind)) {
      const more = contextMenu.button(`Record actions for ${record.message}`);
      item.tabIndex = 0;
      item.className = 'record-actions';
      item.append(more);
      contextMenu.bind(item, record.message, () => {
        const describe = entry => `${timestamp.format(entry.time)} · ${entry.kind}\n${entry.message}`;
        const details = `${context.textContent}\n${record.kind} · ${record.message}`;
        const actions = [{ label: 'Copy details…', run: () => contextMenu.review('Review before copying',
          `${details}\n\nOther apps could read these details. This example leaves the clipboard unchanged.`) }];
        const related = requests.find(pair => pair.includes(record)) ?? operations.find(pair => pair.includes(record));
        if (related) {
          const label = requests.includes(related) ? 'Matching request records' : 'View events for this operation';
          actions.push({ label, run: () => contextMenu.review(label, `${sessions[record.session].name}\n${related.map(describe).join('\n')}`) });
        }
        const logsLink = statement.querySelector('button');
        if (logsLink) actions.push({ label: logsLink.textContent, run: () => logsLink.click() });
        if (record.kind === 'Error' || record.kind === 'Critical') {
          actions.push({ label: 'Review problem report', run: () => contextMenu.review('Review problem report',
            `${details}\n\nReview the details and destination before sharing a report. No report is submitted here.`) });
        }
        return actions;
      }, more);
    }
    return item;
  }

  function reset(field) {
    state[field] = defaults[view][field];
    if (field === 'when') {
      delete state.from;
      delete state.to;
    }
    if (field === 'scope') delete state.session;
  }
  function filterRange(state, view) {
    const now = Date.now();
    const start = state.when === 'Today' ? new Date().setHours(0, 0, 0, 0)
      : state.when === 'Custom' ? new Date(state.from) : state.when === 'Any time' ? -Infinity : now - periods[state.when] * 60000;
    const end = state.when === 'Custom' ? new Date(state.to) : now;
    const criteria = {
      when: state.when === 'Custom' ? `${local.format(start)} – ${local.format(end)}` : state.when,
      kind: view === 'logs' && !['Any level', 'Critical'].includes(state.kind) ? `${state.kind} and above` : state.kind
    };
    return { start, end, criteria };
  }
  function render() {
    clearTimeout(timer);
    const { start, end, criteria: fields } = filterRange(state, view);
    const records = (view === 'logs' ? logs : audit).filter(record => matches(record, start, end));
    const criteria = {
      scope: state.scope === 'Session' ? `Session: ${sessions[state.session].name}` : state.scope,
      ...fields
    };
    const changed = Object.keys(criteria).filter(field => state[field] !== defaults[view][field]);
    const badge = trigger.querySelector('.badge');
    badge.hidden = !changed.length;
    badge.textContent = changed.length;
    trigger.setAttribute('aria-label', `Filter ${view}, ${changed.length} non-default filters`);
    const chips = byId('activity-chips');
    chips.replaceChildren(...changed.map(field => {
      const chip = document.createElement('button');
      chip.setAttribute('aria-label', `Remove ${criteria[field]} filter`);
      if (field === 'kind') chip.append(mark(state.kind), criteria.kind.slice(state.kind.length));
      else chip.append(criteria[field]);
      chip.append(icon('x'));
      chip.onclick = () => {
        reset(field);
        syncFilters();
        render();
        (chips.firstElementChild ?? byId('refresh-activity')).focus();
      };
      return chip;
    }));
    byId('reset-activity').hidden = !changed.length;
    const count = `${records.length} sample record${records.length === 1 ? '' : 's'}`;
    byId('activity-count').textContent = count;
    byId('activity-summary').textContent = `${Object.values(criteria).join(' · ')} · ${count}`;
    byId('activity-query').textContent = state.query ? ` · “${state.query}”` : '';
    byId('activity-records').replaceChildren(...records.map(row));
    byId('activity-empty').textContent = records.length ? ''
      : view === 'audit' && state.scope === 'Application' ? noApplicationAudit
      : state.query ? `No matches. Clear the search or try another ${view === 'audit' ? 'action name' : 'message or value'}.`
      : 'No sample records match. Change the time or reset the filters.';
  }

  function resetFilters(event) {
    Object.keys(defaults[view]).forEach(reset);
    syncFilters();
    render();
    (filters.contains(event.currentTarget) ? byId('activity-scope').querySelector(':checked') : byId('refresh-activity')).focus();
  }
  byId('reset-activity').onclick = byId('reset-sheet').onclick = resetFilters;
  byId('refresh-activity').onclick = render;
  search.oninput = () => {
    state.query = search.value;
    clearTimeout(timer);
    timer = setTimeout(render, 300);
  };
  function clearSearch() {
    state.query = search.value = '';
    render();
    search.focus();
  }
  byId('clear-activity').onclick = clearSearch;
  trigger.onclick = () => {
    if (!filters.open) syncFilters();
  };
  filters.ontoggle = () => { filters.querySelector('.filter-sheet').scrollTop = 0; };
  function dismiss() {
    filters.open = false;
    trigger.focus();
  }
  byId('close-filters').onclick = dismiss;
  document.addEventListener('click', event => {
    if (filters.open && !event.composedPath().includes(filters)) filters.open = false;
  });
  document.addEventListener('keydown', event => {
    if (!state || event.key !== 'Escape') return;
    if (filters.open) {
      event.preventDefault();
      dismiss();
    } else if (event.target === search && search.value) {
      event.preventDefault();
      clearSearch();
    }
  });
  compact.addEventListener('toggle', () => {
    if (!state) return;
    if (!compact.open) filters.open = false;
    else if (!filters.open) search.focus();
  });
  matchMedia('(max-width:760px)').addEventListener('change', event => {
    if (state && event.matches && (filters.open || search === document.activeElement)) compact.open = true;
  });
  function navigate() {
    clearTimeout(timer);
    filters.open = false;
    view = location.hash.slice(1);
    state = Object.hasOwn(views, view) ? views[view] : null;
    document.body.dataset.activity = state ? view : '';
    if (!state) return;
    const isLog = view === 'logs';
    byId('activity-title').textContent = byId('activity-label').textContent = isLog ? 'Logs' : 'Audit';
    byId('filter-title').textContent = `Filter ${view}`;
    byId('application-help').textContent = isLog ? 'Application shows only records without a session.' : noApplicationAudit;
    search.placeholder = isLog ? 'Search messages or saved values' : 'Search recorded actions';
    search.setAttribute('aria-label', `Search ${view}`);
    search.value = state.query;
    byId('kind-title').textContent = isLog ? 'Minimum level' : 'Result';
    byId('kind-help').textContent = isLog ? 'Includes this level and higher levels.' : 'Matches the recorded result only.';
    choices('kind', isLog ? levels : outcomes);
    render();
  }
  choices('scope', ['All activity', 'Application', 'Session']);
  choices('when', Object.keys(periods));
  window.addEventListener('hashchange', navigate);
  navigate();
  if (state && new URLSearchParams(location.search).get('filters') === view) {
    if (compact.offsetWidth) compact.open = true;
    syncFilters();
    filters.open = true;
  }
  // The chat strip uses the same sample rows, never the workspace's editable scope.
  return { icon, row, levels, outcomes, sample, periods, populate, mark, filterRange, periodIssue, read(type, chat) {
    const session = new Map([['project', 0], ['release', 1]]).get(chat);
    if (session === undefined) return [];
    return (type === 'audit' ? audit : logs).filter(record => record.session === session);
  } };
})();
