const items = {
  'builtin-secrets': ['Keep secrets out of scripts and definitions', 'Use named parameters instead of sensitive values.'],
  writing: ['My writing preferences', 'Start with the decision and give one example.'],
  csharp: ['C# development', 'Follow project conventions for .NET code.'],
  review: ['Code review conventions', 'Prioritise defects and missing tests.'],
  standards: ['Documentation standards', 'Explain each task with a worked example.'],
  'builtin-lock': ['Lock the machine', 'Lock the current Windows session.'],
  'builtin-restart': ['Restart the machine', 'Ask before restarting. Never force apps to close.'],
  'builtin-shutdown': ['Shut down the machine', 'Ask before shutting down. Never force apps to close.'],
  'code-review': ['Code review', 'Review changes for regressions.'],
  meeting: ['Meeting notes', 'Organise decisions and actions.'],
  source: ['Release notes', 'Turn a list of changes into a short update.'],
  weekly: ['Weekly update', 'Highlight progress, risks and next steps.'],
  writer: ['Technical writer', 'Explain technical tasks for new readers.'],
  designer: ['Design reviewer', 'Review navigation and accessibility.'],
  'builtin-kora': ['Kora', 'Tools provided by Kora on this device.'],
  engineering: ['Engineering', 'External server · No connection in this study.'],
  'builtin-rewrite': ['Rewrite for clarity', 'Simplify text without changing its meaning.'],
  summary: ['Summarise a report', 'Highlight decisions, actions and open questions.'],
  minutes: ['Draft meeting minutes', 'Turn notes into a record of the meeting.']
};

function element(tag, text, className) {
  const node = document.createElement(tag);
  if (text) node.textContent = text;
  if (className) node.className = className;
  return node;
}

function icon(id) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  const use = document.createElementNS(svg.namespaceURI, 'use');
  use.setAttribute('href', `#${id}`);
  svg.setAttribute('aria-hidden', 'true');
  svg.append(use);
  return svg;
}

const kinds = { instructions: 'instruction', skills: 'skill', servers: 'MCP server', agents: 'agent', prompts: 'prompt', empty: 'instruction' };
const sampleFolders = {
  instructions: ['D:\\Work\\Team\\Instructions', 'D:\\Projects\\Engineering\\Guidelines', 'D:\\Personal\\Writing'],
  skills: ['D:\\Work\\Team\\Skills'], agents: ['D:\\Personal\\Agents'],
  prompts: ['D:\\Work\\Prompts'], empty: []
};
const serverFiles = ['D:\\Work\\Engineering\\mcp.json'];
const userFolders = structuredClone(sampleFolders);
const collectionPath = (type, n) => `D:\\Personal\\Collection ${n}\\${type === 'servers' ? 'mcp.json' : kinds[type] + 's'}`;
const locationList = type => type === 'servers' ? serverFiles : userFolders[type];

// The menu comparison links to a separate page. Carry only sample IDs, never paths.
const parameters = new URLSearchParams(location.search);
for (const [type, paths] of Object.entries(sampleFolders)) {
  if (!parameters.has(type)) continue;
  const ids = parameters.get(type).split(',').filter(id => /^\d+$/.test(id)).map(Number).filter(Number.isSafeInteger);
  userFolders[type] = [...new Set(ids)].map(id => paths[id] ?? collectionPath(type, id - paths.length + 1));
}
function documentLink(hash) {
  const query = new URLSearchParams({ off: [...off].join(',') });
  for (const [type, paths] of Object.entries(userFolders)) {
    const defaults = sampleFolders[type];
    if (paths.length === defaults.length && paths.every((path, i) => path === defaults[i])) continue;
    const ids = paths.map(path => defaults.includes(path) ? defaults.indexOf(path)
      : defaults.length + Number(path.match(/Collection (\d+)/)[1]) - 1);
    query.set(type, ids.join(','));
  }
  return `documents.html?${query}#${hash}`;
}

function syncUserAdd(type) {
  const group = document.querySelector(`#${type}.catalogue [data-group="User"],[data-type="${type}"] [data-group="User"]`);
  const add = group.querySelector('.add');
  const reason = group.querySelector('.no-location');
  add.disabled = !locationList(type).length;
  reason.hidden = !add.disabled;
  if (add.disabled) add.setAttribute('aria-describedby', reason.id);
  else add.removeAttribute('aria-describedby');
}
const folderDialog = element('dialog', '', 'locations');
folderDialog.setAttribute('aria-labelledby', 'locations-title');
document.body.append(folderDialog);
for (const dialog of document.querySelectorAll('dialog')) {
  dialog.addEventListener('keydown', event => {
    if (event.key === 'Escape') {
      event.preventDefault();
      dialog.close('cancel');
    }
  });
}

function showLocations(type, restorePath) {
  const paths = locationList(type);
  const file = type === 'servers';
  const noun = file ? 'file' : 'folder';
  const heading = element('h2', `User ${noun}s for ${kinds[type]}s`);
  heading.id = 'locations-title';
  const explanation = element('p', `Removing a ${noun} from this list stops Kora looking there. It doesn’t delete any files.`);
  const list = element('ul');
  const add = element('button', file ? 'Add file' : 'Add folder');
  const done = element('button', 'Done', 'primary');
  const actions = element('div', '', 'dialog-actions');
  actions.append(add, done);
  folderDialog.replaceChildren(heading, explanation, list, element('small', 'Offline example · Add and Change use sample paths.'), actions);
  function choose(index) {
    let n = 1;
    let path;
    do {
      path = collectionPath(type, n++);
    } while (paths.includes(path));
    paths[index] = path;
    render();
  }
  function render() {
    syncUserAdd(type);
    list.replaceChildren();
    if (!paths.length) list.append(element('li', `No ${noun}s yet. Choose ${add.textContent} to add one, then Done.`));
    if (restorePath && !paths.includes(restorePath)) {
      const restore = element('button', 'Restore draft folder');
      restore.onclick = () => { paths.push(restorePath); render(); done.focus(); };
      const row = element('li');
      row.append(element('span', restorePath), restore);
      list.append(row);
    }
    paths.forEach((path, index) => {
      const row = element('li');
      const change = element('button');
      const remove = element('button');
      change.append(icon('pencil'));
      remove.append(icon('remove'));
      change.title = `Change ${noun}`;
      remove.title = 'Remove from list';
      change.setAttribute('aria-label', `Change ${path}`);
      remove.setAttribute('aria-label', `Remove ${path} from list`);
      change.onclick = () => { choose(index); list.children[index].querySelector('button').focus(); };
      remove.onclick = () => { paths.splice(index, 1); render(); add.focus(); };
      row.append(element('span', path), change, remove);
      list.append(row);
    });
  }
  add.onclick = () => choose(paths.length);
  done.onclick = () => folderDialog.close();
  render();
  folderDialog.showModal();
}

const comparison = !document.querySelector('.documents');
const off = new Set((parameters.get('off') ?? 'builtin-restart,builtin-rewrite,standards').split(','));
function componentRow(id, group, type) {
  const [name, description] = items[id];
  const row = element('div', '', 'component');
  const link = element('a', name);
  link.href = comparison ? documentLink(id) : `#${id}`;
  link.dataset.item = id;
  link.setAttribute('aria-label', name);
  link.append(element('small', description));
  if (!comparison) {
    link.append(element('small', '', 'item-meta'));
    const symbol = icon({ skills: 'grid', agents: 'person', servers: 'plug', prompts: 'terminal' }[type] ?? 'file');
    symbol.classList.add('item-icon');
    link.prepend(symbol);
  }
  if (comparison && id === 'summary') link.setAttribute('aria-current', 'true');
  row.append(link);
  const optionalInStudy = group === 'Built-in' || type === 'instructions' || (!comparison && type !== 'servers');
  if (!comparison || optionalInStudy) {
    const toggle = element('button', '', optionalInStudy ? 'use' : 'use overview-only');
    toggle.setAttribute('role', 'switch');
    toggle.setAttribute('aria-label', `Use ${name}`);
    function sync() {
      toggle.setAttribute('aria-checked', String(!off.has(id)));
    }
    toggle.onclick = () => {
      if (off.has(id)) off.delete(id); else off.add(id);
      sync();
      if (comparison) syncComparisonLinks();
    };
    sync();
    row.append(toggle);
  }
  return row;
}

function syncComparisonLinks() {
  for (const link of document.querySelectorAll('[data-item]')) link.href = documentLink(link.dataset.item);
}
if (comparison) folderDialog.addEventListener('close', syncComparisonLinks);

for (const group of document.querySelectorAll('[data-group]')) {
  const type = group.closest('.catalogue')?.id ?? group.closest('[data-type]').dataset.type;
  const scope = group.dataset.group;
  const ids = group.dataset.items.split(' ').filter(Boolean);
  const head = element('div', '', 'group-head');
  const expand = element('button');
  expand.append(icon('down'), scope, element('span', String(ids.length), 'count'));
  expand.setAttribute('aria-expanded', 'true');
  const rows = element('div', '', 'rows');
  expand.onclick = () => {
    rows.hidden = !rows.hidden;
    expand.setAttribute('aria-expanded', String(!rows.hidden));
  };
  head.append(expand);
  if (scope === 'User') {
    const folders = element('button', type === 'servers' ? 'Files' : 'Folders', 'folders');
    folders.prepend(icon('folder'));
    folders.title = `User ${folders.textContent.toLowerCase()} for ${kinds[type]}s`;
    folders.setAttribute('aria-label', folders.title);
    folders.onclick = () => showLocations(type);
    head.append(folders);
  }
  if (scope !== 'Built-in') {
    const add = element('button', '+', 'add');
    add.title = `Add ${scope} ${kinds[type]}`;
    add.setAttribute('aria-label', add.title);
    if (type === 'servers') {
      const menu = element('div', `New ${kinds[type]}…`, 'add-menu');
      menu.popover = 'auto';
      add.popoverTargetElement = menu;
      head.append(add, menu);
    } else {
      if (comparison) add.onclick = () => location.assign(documentLink(`new-${type}-${scope}`));
      head.append(add);
    }
  }
  for (const id of ids) rows.append(componentRow(id, scope, type));
  group.append(head);
  if (scope === 'User') {
    const reason = element('p', type === 'servers' ? 'No User files. Choose Files, then Add file.'
      : `No User folders for ${kinds[type]}s. Choose Folders, then Add folder.`, 'no-location');
    reason.id = `no-${type}-location`;
    group.append(reason);
    syncUserAdd(type);
  }
  group.append(rows);
}
