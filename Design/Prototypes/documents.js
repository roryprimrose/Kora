const find = selector => document.querySelector(selector);
const workspace = find('.workspace');
const context = find('.context');
const panel = find('.documents');
const panelSwitch = find('.panel-switch');
const tree = find('.tree');
const tabs = find('.tabs');
const closedFiles = new Set();
const sourceView = find('.paper .editor');
const preview = find('.paper .rendered');
const draft = find('.draft');
const save = find('.save');
const pending = find('.pending');
const saveError = find('#save-error');
const deletions = find('#save-deletions');
const edit = find('.edit');
const revertAll = find('.revert-all');
const revert = find('.revert');
const remove = find('.delete');
const addItem = find('#add-item');
addItem.querySelector('[type=button]').onclick = () => addItem.close('cancel');
const leave = find('#leave');
const listButton = find('.show-list');
const modes = find('.modes');
const routes = { source: 'SKILL.md', format: 'scripts/format.ts', nested: 'scripts/shared/format.ts', example: 'fixtures/example.json', browser: 'Changelog' };
const selected = {};
const changes = new Map();
const deleted = new Map();
const editing = new Set();
let current, path, mode, lastURL, newDraft, parentFolder;
let nextId = 1;
const starters = {
  instructions: ['clear-writing', 'Use plain language when writing guidance.', 'Start with the main point. Explain unfamiliar terms and give one concrete example.'],
  prompts: ['summarise-notes', 'Turn notes into a short summary.', 'Summarise my notes in three bullets. List decisions and next steps separately.'],
  agents: ['draft-reviewer', 'Review a draft for clarity.', 'Identify unclear passages and suggest one concrete revision for each. Preserve the author’s meaning.'],
  skills: ['plan-meeting', 'Prepare a meeting agenda.', 'Group the supplied topics by decision. List the questions to settle and the expected outcome for each topic.']
};
const primaryName = (type, name) => type === 'skills' ? 'SKILL.md' : `${name}.${type === 'instructions' ? type : kinds[type]}.md`;
const parentOf = file => file.slice(0, file.lastIndexOf('/') + 1);
const isPage = file => current === 'source' && file === 'Changelog';
const primary = () => targets.has(current) ? primaryName(targets.get(current).type, targets.get(current).name) : Object.keys(componentFiles[current])[0];
const names = () => [...new Set([primary(), ...Object.keys(componentFiles[current]), ...changes.keys()])];
const original = file => Object.hasOwn(componentFiles[current], file) ? componentFiles[current][file] : undefined;
const content = file => changes.get(file) ?? original(file);
const writable = () => !current.startsWith('builtin-') && current !== 'engineering';
const multiple = () => ['skills', 'agents'].includes(targets.get(current)?.type);
const changeKind = file => deleted.has(file) ? 'Deleted' : original(file) === undefined ? 'Added' : 'Changed';
const koraRoot = type => `%APPDATA%\\Kora\\${type === 'agents' ? 'OwnedAgents-v1' : type[0].toUpperCase() + type.slice(1)}`;
const targets = new Map();
for (const link of context.querySelectorAll('[data-item]')) {
  const id = link.dataset.item;
  const type = link.closest('.catalogue').id;
  if (!starters[type] || id.startsWith('builtin-')) continue;
  const scope = link.closest('[data-group]').dataset.group;
  const name = type === 'skills' ? items[id][0].toLowerCase().replaceAll(' ', '-') : Object.keys(componentFiles[id])[0].split('.')[0];
  targets.set(id, { type, category: type, scope, name, root: scope === 'User' ? sampleUserRoots[id] : koraRoot(type) });
}

function targetPath({ type, root, name }) {
  const folder = type === 'skills' ? `${name}\\` : '';
  return `${root}\\${folder}${primaryName(type, name)}`;
}

function describeList(category) {
  if (category === 'servers') return;
  const list = document.getElementById(category);
  const links = list.querySelectorAll('[data-item]');
  for (const link of links) {
    const id = link.dataset.item;
    const target = targets.get(id);
    const files = Object.keys(componentFiles[id]).filter(file => !file.endsWith('/') && file !== 'Changelog');
    const details = [];
    if (!target) details.push('Read-only');
    if (target) details.push(targetPath(target));
    else if (id !== 'builtin-kora' && id !== 'engineering') details.push(files[0]);
    if (files.length > 1) details.push(`${files.length} files`);
    if (target?.scope === 'User' && !userFolders[category].includes(target.root)) {
      details.push('Folder no longer listed. Check Folders before editing.');
    }
    link.querySelector('.item-meta').textContent = details.join(' · ');
  }
  const enabled = list.querySelectorAll('.use[aria-checked=true]').length;
  find('.totals').textContent = `${links.length} ${kinds[category]}${links.length === 1 ? '' : 's'} · ${enabled} on`;
}

context.addEventListener('click', event => {
  if (workspace.classList.contains('overview') && event.target.closest('.use')) {
    describeList(event.target.closest('.catalogue').id);
  }
});

function showList(open) {
  context.classList.toggle('expanded', open);
  listButton.setAttribute('aria-expanded', String(open));
  listButton.textContent = open ? 'Hide list' : 'Show list';
  if (!open) context.scrollTop = 0;
  else showLocationHint();
}
function showLocationHint() {
  context.querySelector('.catalogue:not([hidden]) .no-location:not([hidden])')?.scrollIntoView({ block: 'nearest' });
}
listButton.onclick = () => showList(!context.classList.contains('expanded'));

function folder(parent, name, root = false) {
  const directory = element('details');
  const heading = element('summary');
  heading.append(icon('down'));
  if (!root) heading.append(icon('folder'));
  heading.append(name);
  const contents = element('div', '', 'children');
  directory.open = true;
  directory.append(heading, contents);
  parent.append(directory);
  return contents;
}

function closeFiles(groups) {
  const remaining = [...tabs.children].filter(item => !item.hidden && !groups.includes(item));
  // Leaving the component uses the normal review before any tabs are hidden.
  if (!remaining.length) { panelSwitch.click(); return; }
  for (const group of groups) {
    closedFiles.add(group.querySelector('a').dataset.file);
    group.hidden = true;
  }
  if (closedFiles.has(path)) remaining.at(-1).querySelector('a').click();
  tabs.querySelector('[aria-current]').focus();
}

function fileActions(file, entry) {
  const actions = [{ label: 'Open', run: () => entry.click() }];
  if (!writable() || isPage(file)) return actions;
  if (multiple()) actions.push({ label: 'Add file…', run: () => addCompanion('file', parentOf(file)) });
  if (!deleted.has(file)) actions.push({ label: 'Edit', run: () => { entry.click(); edit.click(); } });
  if (file !== primary() && !deleted.has(file)) {
    actions.push({ label: 'Rename file…', run: () => addCompanion('file', parentOf(file), file) });
    if (original(file) !== undefined) {
      actions.push(null, { label: 'Delete file', danger: true, run: () => { entry.click(); remove.click(); } });
    }
  }
  if (deleted.has(file) || (file !== primary() && original(file) === undefined)) {
    actions.push({ label: deleted.has(file) ? 'Undo delete' : 'Discard file…', run: () => { entry.click(); revert.click(); } });
  }
  return actions;
}

function buildFiles() {
  tree.replaceChildren();
  tabs.replaceChildren();
  if (multiple()) {
    const tools = element('div', '', 'file-tools');
    for (const kind of ['file', 'folder']) {
      const add = element('button', `New ${kind}`);
      add.prepend(icon(kind));
      add.onclick = () => addCompanion(kind);
      tools.append(add);
    }
    tree.append(tools);
    if (targets.get(current).type === 'agents') tree.append(element('small', 'Companion files · Design proposal', 'proposal'));
  }
  const root = folder(tree, items[current][0], true);
  const directories = new Map([['', root]]);
  const files = names();
  tree.hidden = find('.tree-switch').hidden = files.length === 1 && !multiple();
  for (const file of files) {
    const parts = file.split('/');
    const name = parts.pop();
    let parent = '';
    for (const piece of parts) {
      const key = `${parent}${piece}/`;
      if (!directories.has(key)) directories.set(key, folder(directories.get(parent), piece));
      parent = key;
    }
    if (!name) {
      const heading = directories.get(file).previousElementSibling;
      heading.dataset.folder = file;
      if (changes.has(file)) {
        heading.append(element('span', 'Added', 'badge'));
        if (!files.some(other => other !== file && other.startsWith(file))) {
          const undo = element('button', 'Undo');
          undo.setAttribute('aria-label', `Undo new folder ${file}`);
          undo.onclick = event => {
            event.preventDefault();
            changes.delete(file);
            parentFolder = parentOf(file.slice(0, -1));
            buildFiles();
            showFile(path, mode);
            find('.tree-switch summary').focus();
          };
          heading.append(undo);
        }
      }
      continue;
    }
    const tab = element('a');
    const route = current === 'source' ? Object.keys(routes).find(key => routes[key] === file) ?? current : current;
    tab.href = `#${route}`;
    tab.dataset.file = file;
    tab.title = file;
    const symbol = name.endsWith('.md') ? 'md' : isPage(file) ? 'globe' : 'file';
    tab.append(icon(symbol), name);
    const entry = tab.cloneNode(true);
    entry.className = 'file';
    const siblings = files.filter(other => other !== file && other.split('/').at(-1) === name);
    if (siblings.length) {
      let depth = 1;
      while (depth < parts.length && siblings.some(other => other.endsWith([...parts.slice(-depth), name].join('/')))) depth++;
      tab.append(element('span', parts.slice(-depth).join('/') || 'Root', 'parent'));
    }
    const row = element('div', '', 'file-row');
    const more = contextMenu.button(`File actions for ${file}`);
    row.append(entry, more);
    (isPage(file) ? folder(tree, 'Web pages', true) : directories.get(parent)).append(row);
    contextMenu.bind(row, file, () => fileActions(file, entry), more, entry);
    const group = element('span', '', 'file-tab');
    group.hidden = closedFiles.has(file);
    const close = element('button');
    close.title = `Close ${file}`;
    close.setAttribute('aria-label', close.title);
    close.append(icon('x'));
    close.onclick = () => closeFiles([group]);
    group.append(tab, close);
    contextMenu.tab(group, file, closeFiles, tree.hidden ? null : () => {
      find('.tree-switch').open = panel.clientWidth <= 590;
      for (let directory = entry.closest('details'); directory; directory = directory.parentElement.closest('details')) directory.open = true;
      entry.focus();
    });
    tabs.append(group);
  }
  panelSwitch.querySelector('.count').textContent = tabs.childElementCount;
}

function markChanges() {
  pending.hidden = save.hidden = revertAll.hidden = !changes.size;
  revertAll.textContent = newDraft ? 'Cancel draft' : 'Revert all';
  save.textContent = `Save all (${changes.size})`;
  if (changes.size) {
    const target = targets.get(current);
    find('#save-scope').textContent = `${target.scope} · ${targetPath(target)} · Saving leaves this example off.`;
    deletions.hidden = !deleted.size;
    deletions.textContent = deleted.size ? `Save all will delete: ${[...deleted.keys()].join(', ')}` : '';
    if (!saveError.hidden) showSaveIssue();
  } else {
    saveError.hidden = true;
    saveError.textContent = '';
  }
  for (const button of panel.querySelectorAll('[data-file]')) {
    const file = button.dataset.file;
    const changed = changes.has(file);
    const kind = changed ? changeKind(file) : '';
    button.dataset.change = kind;
    button.setAttribute('aria-label', file + (changed ? `, ${kind}, unsaved changes` : ''));
    button.title = changed ? `${file} · ${kind}` : file;
  }
  if (!current) return;
  find('.reader .script-scope').hidden = !['builtin-lock', 'builtin-restart', 'builtin-shutdown'].includes(current);
  if (current === 'weekly') weeklyStudy.editor(path, content(path));
  else find('.tool-issue').hidden = true;
  const state = find('.state');
  const readOnly = !writable() || isPage(path);
  const added = original(path) === undefined;
  const removed = deleted.has(path);
  edit.hidden = readOnly || removed || editing.has(path);
  remove.hidden = readOnly || path === primary() || removed || added;
  revert.hidden = !changes.has(path) || (newDraft && path === primary() && content(path) === newDraft.starter);
  revert.textContent = removed ? 'Undo delete' : !added ? 'Revert file' : path === primary() ? 'Reset text' : 'Discard file';
  state.replaceChildren();
  if (readOnly) state.append(icon('lock'), 'Read-only');
  else state.textContent = removed ? 'Deleted · Not saved' : changes.has(path) ? `${changeKind(path)} · Not saved` : editing.has(path) ? 'Editing' : 'Viewing';
}

function renderMarkdown(text) {
  if (current === 'source' && text === release[path]) {
    preview.replaceChildren(samples.querySelector('.article').cloneNode(true));
    return;
  }
  const article = element('article', '', 'article');
  // Render only the offline examples' headings, paragraphs and inline code. Drafts are never HTML.
  for (const block of text.replace(/^---\n[\s\S]*?\n---\n/, '').trim().split(/\n{2,}/)) {
    const part = element(block.startsWith('# ') ? 'h1' : block.startsWith('## ') ? 'h2' : 'p');
    block.replace(/^##? /, '').split('`').forEach((value, i) => part.append(i % 2 ? element('code', value) : value));
    article.append(part);
  }
  preview.replaceChildren(article);
}

function showFile(file, view = 'Source') {
  path = file;
  closedFiles.delete(file);
  parentFolder = parentOf(file);
  mode = view;
  const markdown = file.endsWith('.md');
  const web = isPage(file);
  const text = content(file);
  for (const button of panel.querySelectorAll('[data-file]')) {
    if (button.dataset.file !== file) { button.removeAttribute('aria-current'); continue; }
    button.setAttribute('aria-current', 'true');
    if (tabs.contains(button)) button.parentElement.hidden = false;
    for (let parent = button.closest('details'); parent; parent = parent.parentElement.closest('details')) parent.open = true;
  }
  tabs.querySelector('[aria-current]').parentElement.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  if (panel.clientWidth <= 590) find('.tree-switch').open = false;
  find('.path').textContent = file.replaceAll('/', ' / ');
  find('.component-name').textContent = items[current][0];
  find('.language').textContent = web ? 'Offline' : markdown ? 'Markdown' : file.endsWith('.ts') ? 'TypeScript' : file.endsWith('.ps1') ? 'PowerShell' : file.endsWith('.json') || file === 'Sample metadata' ? 'JSON' : 'Text';
  find('.browserbar').hidden = !web;
  find('.crumb').hidden = web;
  modes.hidden = !markdown;
  for (const button of modes.children) button.setAttribute('aria-pressed', String(button.textContent === mode));
  find('.paper').classList.toggle('split', mode === 'Split');
  const editable = editing.has(file) && !deleted.has(file);
  draft.hidden = !editable || mode === 'Preview';
  draft.value = editable ? text : '';
  draft.setAttribute('aria-label', `Edit ${file}`);
  sourceView.hidden = editable || mode === 'Preview' || web;
  if (current === 'source' && text === release[file]) {
    sourceView.replaceChildren(...samples.querySelector(highlighted[file]).cloneNode(true).children);
  } else {
    sourceView.replaceChildren(...text.split('\n').map(line => element('div', line)));
  }
  preview.hidden = !web && mode === 'Source';
  if (web) preview.replaceChildren(samples.querySelector('.webpage').cloneNode(true));
  else if (markdown) renderMarkdown(text);
  else preview.replaceChildren();
  sourceView.scrollTop = preview.scrollTop = 0;
  markChanges();
}

edit.onclick = () => {
  editing.add(path);
  showFile(path, mode === 'Preview' ? 'Source' : mode);
  draft.focus();
};
draft.oninput = () => {
  if (draft.value === original(path)) changes.delete(path);
  else changes.set(path, draft.value);
  if (mode === 'Split') renderMarkdown(draft.value);
  markChanges();
};
function askName(title, label, suggestion, parents, parent, action, describe, validate, accept) {
  const form = addItem.querySelector('form');
  const input = form.elements.entry;
  const select = form.elements.parent;
  const error = find('#add-error');
  const submit = form.querySelector('.primary');
  find('#add-title').textContent = title;
  find('#name-label').textContent = label;
  input.value = suggestion;
  select.replaceChildren(...parents);
  select.value = parent;
  select.parentElement.hidden = parents.length < 2;
  submit.textContent = action;
  function check() {
    find('#destination').textContent = describe(input.value, select.value);
    error.textContent = validate(input.value, select.value);
    error.hidden = !error.textContent;
    input.setAttribute('aria-invalid', String(!error.hidden));
    submit.disabled = !error.hidden;
  }
  form.oninput = check;
  form.onsubmit = event => {
    event.preventDefault();
    check();
    if (submit.disabled) return;
    addItem.close();
    accept(input.value, select.value);
  };
  check();
  addItem.showModal();
  input.select();
}

function creationFolders(type, roots) {
  if (roots.length === 1) return { options: [new Option(roots[0])], selected: roots[0] };
  const counts = new Map(roots.map(root => [root, 0]));
  for (const [id, target] of targets) {
    if (target.scope !== 'User' || target.type !== type || !counts.has(target.root) || id === newDraft?.id) continue;
    counts.set(target.root, counts.get(target.root) + 1);
  }
  const options = roots.map(root => {
    const count = counts.get(root);
    return new Option(`${root} · ${count} ${kinds[type]}${count === 1 ? '' : 's'}`, root);
  });
  const selected = roots.toSorted((a, b) => counts.get(b) - counts.get(a)
    || a.localeCompare(b, 'en', { sensitivity: 'accent' }) || a.localeCompare(b, 'en'))[0];
  return { options, selected };
}

const reserved = /^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)/i;
function createComponent(category, scope) {
  const type = category === 'empty' ? 'instructions' : category;
  const roots = scope === 'User' ? userFolders[category] : [koraRoot(type)];
  if (!roots.length) {
    find(`#${category} .folders`).focus();
    return;
  }
  const folders = creationFolders(type, roots);
  const [example, description, body] = starters[type];
  const taken = (name, root) => [...targets.values()].some(item => item.type === type && item.root === root && item.name === name);
  let suggestion = example;
  for (let i = 2; roots.some(root => taken(suggestion, root)); i++) suggestion = `${example}-${i}`;
  const proposal = type === 'instructions' && scope === 'User' ? 'New User instructions are a design proposal. ' : '';
  askName(`New ${scope} ${kinds[type]}`, 'Name', suggestion, folders.options, folders.selected, 'Start draft',
    (name, root) => `${targetPath({ type, root, name })}\n${proposal}Nothing is saved until you choose Save all.`,
    (name, root) => {
      if (!/^[a-z0-9][a-z0-9-]{0,63}$/.test(name) || name.endsWith('-') || reserved.test(name))
        return 'Use up to 64 lowercase letters (a–z) or digits, with hyphens only between them. Avoid reserved device names.';
      return taken(name, root) ? 'That name is already in this folder. Choose another name or folder.' : '';
    },
    (name, root) => {
      const id = `draft-${nextId++}`;
      const format = type === 'instructions' ? 'kora-format: 1\n' : type === 'prompts' ? 'kora-format: 2\n' : '';
      const starter = `---\n${format}name: ${name}\ndescription: ${description}\n---\n\n${body}\n`;
      newDraft = { id, starter, origin: location.hash || '#instructions', previous: selected[category] };
      items[id] = [name, description];
      targets.set(id, { type, category, scope, name, root });
      componentFiles[id] = {};
      off.add(id);
      const group = find(`#${category} [data-group="${scope}"]`);
      const row = componentRow(id, scope, type);
      row.querySelector('.use').hidden = true;
      row.append(element('span', 'Draft', 'draft-tag'));
      group.querySelector('.rows').append(row);
      group.querySelector('.count').textContent = group.querySelector('.rows').childElementCount;
      history.pushState(null, '', `#${id}`);
      display(location.hash, true);
    });
}

for (const button of context.querySelectorAll('.add')) {
  const type = button.closest('.catalogue').id;
  if (type === 'servers') continue;
  button.onclick = () => guard(() => createComponent(type, button.closest('[data-group]').dataset.group));
}
for (const button of context.querySelectorAll('.folders')) {
  const type = button.closest('.catalogue').id;
  button.onclick = () => {
    const target = targets.get(current);
    showLocations(type, changes.size && target?.scope === 'User' && target.category === type ? target.root : null);
  };
}

function addCompanion(kind, destination = parentFolder, rename) {
  const directory = kind === 'folder';
  const files = names();
  const parents = new Set(['']);
  for (const file of files) {
    let parent = '';
    for (const piece of file.split('/').slice(0, -1)) {
      parent += `${piece}/`;
      parents.add(parent);
    }
  }
  const taken = (name, parent) => files.some(file => file.toLowerCase() === (parent + name).toLowerCase()
    || file.toLowerCase().startsWith(`${parent}${name}/`.toLowerCase()));
  const suggest = suffix => directory ? `references${suffix}` : `notes${suffix}.md`;
  let suggestion = suggest('');
  for (let i = 2; taken(suggestion, destination); i++) suggestion = suggest(`-${i}`);
  const options = (rename ? [destination] : [...parents]).map(value => new Option(value || 'Component root', value));
  const title = rename ? 'Rename file' : `New ${kind}`;
  askName(title, directory ? 'Folder name' : 'File name', rename ? rename.slice(destination.length) : suggestion,
    options, destination, rename ? title : `Add ${kind}`,
    (name, parent) => `${items[current][0]} / ${parent}${name}\n` + (rename
      ? `Replace ${rename} with this name in the draft. Save all applies the change.`
      : `Only this ${kinds[targets.get(current).type]} draft changes.`),
    (name, parent) => {
      if (!name || name.length > 80 || name.endsWith('.') || name.trim() !== name || /[\\/:*?"<>|\x00-\x1f]/.test(name) || reserved.test(name))
        return 'Enter one name up to 80 characters. Avoid path separators, reserved names, invalid characters and a trailing dot.';
      if (rename && !name.endsWith(rename.slice(rename.lastIndexOf('.')))) return 'Keep the current file extension.';
      if (!rename && !directory && !/^.+\.(md|txt|json)$/i.test(name)) return 'Use a text file ending in .md, .txt or .json in this example.';
      if (parent.split('/').length + Number(directory) > 4 || (parent + name + (directory ? '/a.md' : '')).length > 200)
        return 'Choose a shorter path. Allow up to three folders and 200 characters including the file name.';
      if (taken(name, parent)) return 'That name is already in this folder. Use a different name or undo the deletion.';
      if (!rename && !directory && files.filter(file => !isPage(file) && !file.endsWith('/') && !deleted.has(file)).length >= 32)
        return 'This component has 32 files. Remove a companion file before adding another.';
      return '';
    },
    (name, parent) => {
      const file = parent + name + (directory ? '/' : '');
      changes.set(file, rename ? content(rename) : '');
      if (rename) {
        if (original(rename) === undefined) changes.delete(rename);
        else {
          deleted.set(rename, content(rename));
          changes.set(rename, content(rename));
        }
        editing.delete(rename);
      }
      buildFiles();
      if (!directory) { editing.add(file); showFile(file); draft.focus(); return; }
      parentFolder = file;
      markChanges();
      find('.state').textContent = `Folder added · ${file}`;
      find('.file-tools button').focus();
    });
}

function resetDraft() {
  changes.clear();
  deleted.clear();
  editing.clear();
}

function discardAll() {
  resetDraft();
  if (newDraft) {
    const { id, origin, previous } = newDraft;
    const category = targets.get(id).category;
    const row = find(`[data-item="${id}"]`).closest('.component');
    const group = row.closest('[data-group]');
    row.remove();
    group.querySelector('.count').textContent = group.querySelector('.rows').childElementCount;
    selected[category] = previous;
    targets.delete(id);
    off.delete(id);
    delete items[id];
    delete componentFiles[id];
    newDraft = null;
    history.replaceState(null, '', origin);
    display(origin);
  } else {
    buildFiles();
    showFile(original(path) === undefined ? primary() : path);
  }
}

function saveIssue() {
  const target = targets.get(current);
  if (target.scope === 'User' && !userFolders[target.category].includes(target.root)) {
    return 'This User folder is no longer listed. In Folders, choose Restore draft folder before saving.';
  }
  const encoder = new TextEncoder();
  let count = 0;
  let total = 0;
  for (const file of names()) {
    if (deleted.has(file) || file.endsWith('/') || isPage(file)) continue;
    const size = encoder.encode(content(file)).length;
    if (size > 65536) return `Reduce ${file} to 64 KiB or less before saving.`;
    total += size;
    count++;
  }
  return count > 32 || total > 1048576 ? 'Reduce the draft to 32 files and 1 MiB in total before saving.' : '';
}

function showSaveIssue() {
  const issue = saveIssue();
  saveError.textContent = issue;
  saveError.hidden = !issue;
  return issue;
}

folderDialog.addEventListener('close', () => {
  if (workspace.classList.contains('overview')) describeList(find('.catalogue:not([hidden])').id);
  showLocationHint();
  if (changes.size && !saveError.hidden) showSaveIssue();
});

function saveAll() {
  if (!changes.size || showSaveIssue()) return false;
  componentFiles[current] = Object.fromEntries(names().filter(file => !deleted.has(file)).map(file => [file, content(file)]));
  if (current === 'weekly') weeklyStudy.showBadge();
  const row = find(`[data-item="${current}"]`).closest('.component');
  row.querySelector('.draft-tag')?.remove();
  const toggle = row.querySelector('.use');
  toggle.hidden = false;
  off.add(current);
  toggle.setAttribute('aria-checked', 'false');
  newDraft = null;
  resetDraft();
  buildFiles();
  showFile(original(path) === undefined ? primary() : path);
  find('.state').textContent = 'Saved in this example · Off';
  return true;
}

function review(action, proceed) {
  const leaving = action === 'leave';
  const single = action === 'file';
  const target = targets.get(current);
  const component = items[current][0];
  const discard = newDraft ? 'Discard draft' : leaving ? 'Close without saving' : 'Revert all';
  const heading = single ? `${revert.textContent} · ${path}?` : leaving ? `Leave ${newDraft ? 'new ' : ''}${component}?`
    : `${discard} · ${component}?`;
  const consequence = newDraft ? 'Discarding removes this new component and all its files.' : 'Discarding restores the last saved version.';
  find('#leave-title').textContent = heading;
  const details = leave.querySelector('.review');
  details.replaceChildren();
  if (single) {
    leave.querySelector('p').textContent = 'Only this file will change. You’ll lose its unsaved edits.';
  } else {
    leave.querySelector('p').textContent = leaving
      ? `${target.scope} · ${targetPath(target)}\nSaving updates only this example and leaves it off. ${consequence}` : consequence;
    if (leaving && target.scope === 'User' && changes.size > 1) {
      leave.querySelector('p').append('\nIn a real User folder, other apps could see changes before all files finish saving.');
    }
    for (const file of changes.keys()) {
      const label = `${changeKind(file)} · ${file}`;
      if (file.endsWith('/') || !leaving) { details.append(element('div', label)); continue; }
      const item = element('details');
      item.append(element('summary', label));
      if (original(file) !== undefined) item.append(element('b', 'Saved'), element('pre', original(file)));
      if (!deleted.has(file)) item.append(element('b', 'Proposed'), element('pre', content(file)));
      details.append(item);
    }
  }
  const confirm = leave.querySelector('.primary');
  const cancel = leave.querySelector('[value=cancel]');
  const drop = leave.querySelector('[value=discard]');
  drop.hidden = !leaving;
  drop.textContent = discard;
  confirm.textContent = single ? revert.textContent : leaving ? save.textContent : discard;
  cancel.textContent = leaving ? 'Keep editing' : 'Cancel';
  const issue = leaving ? showSaveIssue() : '';
  confirm.disabled = !!issue;
  if (issue) leave.querySelector('p').append(element('strong', issue));
  // Read this submission before another caption action can reopen the dialog.
  leave.querySelector('form').onsubmit = event => {
    event.preventDefault();
    const choice = event.submitter?.value;
    leave.close(choice);
    if (choice === 'save') {
      if (leaving) {
        if (!saveAll()) return;
      } else if (!single) discardAll();
    } else if (choice === 'discard') discardAll();
    else return;
    proceed?.();
  };
  leave.showModal();
}

save.onclick = saveAll;
revertAll.onclick = () => review('all');
remove.onclick = () => {
  deleted.set(path, content(path));
  changes.set(path, content(path));
  showFile(path);
  revert.focus();
};
revert.onclick = () => {
  if (deleted.has(path)) {
    const value = deleted.get(path);
    deleted.delete(path);
    if (value === original(path)) changes.delete(path);
    else changes.set(path, value);
    showFile(path);
    return;
  }
  review('file', () => {
    if (original(path) === undefined && path === primary()) changes.set(path, newDraft.starter);
    else changes.delete(path);
    if (original(path) === undefined && path !== primary()) {
      editing.delete(path);
      buildFiles();
      showFile(primary());
    } else showFile(path);
  });
};

function destination(hash) {
  const route = hash.slice(1);
  if (weeklyStudy.routes.includes(route)) return { category: 'skills', item: null, route };
  if (route === 'engineering' || route.startsWith('mcp-')) return { category: 'servers', item: null, route };
  const releaseRoute = Object.hasOwn(routes, route) || route === 'split' || route === 'preview';
  const item = releaseRoute ? 'source' : Object.hasOwn(items, route) ? route : null;
  const key = route.replace(/^overview-/, '');
  const category = item ? find(`[data-item="${item}"]`).closest('.catalogue').id
    : Object.hasOwn(kinds, key) ? key : 'instructions';
  return { category, item, route };
}

function display(hash, openItem = false) {
  if (/^#(?:overview-)?(?:knowledge|sources)$/.test(hash)) {
    location.replace(types.querySelector('[href$="#sources"]').href);
    return;
  }
  const create = /^#new-(instructions|prompts|agents|skills)-(Kora|User)$/.exec(hash);
  if (create) {
    const [, kind, scope] = create;
    history.replaceState(null, '', `#${kind}`);
    display(location.hash);
    const button = find(`#${kind} [data-group="${scope}"] .add`);
    if (button.disabled) find(`#${kind} .folders`).focus();
    else { button.focus(); button.click(); }
    return;
  }
  const { category, item, route } = destination(hash);
  const chat = route === 'weekly-chat' || route === 'weekly-notes';
  context.hidden = chat;
  find('.weekly-chat').hidden = !chat;
  find('.rail [aria-label="Chat"]').classList.toggle('selected', chat);
  find('.rail [aria-label="Customizations"]').classList.toggle('selected', !chat);
  const overview = !item;
  const type = category === 'empty' ? 'instructions' : category;
  const typeHash = `#${type}`;
  const title = [...types.children].find(link => link.hash === typeHash);
  types.dataset.current = typeHash;
  if (overview || current !== item) window.scrollTo(0, 0);
  find('.picker span').textContent = title.textContent;
  find('.toolbar-search span').textContent = `Search ${chat ? 'conversations' : type === 'servers' ? 'MCP servers' : title.textContent.toLowerCase()}`;
  panelSwitch.hidden = overview;
  panelSwitch.href = `#${category}`;
  panelSwitch.title = `Hide document panel and return to ${title.textContent}`;
  panelSwitch.setAttribute('aria-label', panelSwitch.title);
  workspace.classList.toggle('overview', overview);
  for (const list of context.querySelectorAll('.catalogue')) list.hidden = list.id !== category;
  mcpWorkspace.show(category === 'servers' && overview, route);
  if (current !== item) {
    resetDraft();
    closedFiles.clear();
    find('.focus').open = false;
    find('.tree-switch').open = false;
    current = item;
    if (newDraft && current === newDraft.id) changes.set(primary(), newDraft.starter);
    if (current) buildFiles();
  }
  panel.hidden = !current;
  showList(false);
  if (item) selected[category] = item;
  context.querySelector('[data-item][aria-current]')?.removeAttribute('aria-current');
  if (selected[category]) {
    const link = find(`[data-item="${selected[category]}"]`);
    link.setAttribute('aria-current', 'true');
    if (!overview && link.parentElement.parentElement.hidden) link.closest('[data-group]').querySelector('button').click();
  }
  if (overview) describeList(category);
  if (current) {
    const file = names().includes(routes[route]) ? routes[route] : primary();
    if ((openItem || item === 'weekly') && writable()) editing.add(file);
    showFile(file, route === 'split' ? 'Split' : route === 'preview' ? 'Preview' : 'Source');
    if (openItem) (draft.hidden ? sourceView : draft).focus({ preventScroll: true });
  }
  if (category === 'skills') weeklyStudy.show(route);
  if (route === 'locations') {
    showList(true);
    find('#instructions .folders').focus();
    find('#instructions .folders').click();
  }
  lastURL = location.href;
}

function guard(proceed) {
  if (!changes.size) { proceed(); return; }
  review('leave', proceed);
}

document.addEventListener('click', event => {
  const link = event.target.closest('a');
  if (!link || event.defaultPrevented || event.ctrlKey || event.metaKey || event.shiftKey) return;
  event.preventDefault();
  if (link.dataset.file && (current !== 'source' || !Object.values(routes).includes(link.dataset.file))) {
    showFile(link.dataset.file);
    return;
  }
  if (!link.getAttribute('href').startsWith('#')) { guard(() => location.assign(link.href)); return; }
  const hash = link.hash;
  const target = destination(hash);
  const go = () => {
    if (hash !== location.hash) history.pushState(null, '', hash);
    display(hash, link.hasAttribute('data-item'));
    if (link === panelSwitch) {
      const row = target.category === 'servers' ? find('#mcp-list [data-key="builtin-kora"]')
        : context.querySelector('.rows:not([hidden]) [data-item][aria-current]');
      (row ?? find('.picker')).focus({ preventScroll: true });
      row?.scrollIntoView({ block: 'nearest' });
    }
  };
  if (target.item !== current) guard(go);
  else go();
});

for (const button of modes.children) {
  button.onclick = () => {
    if (current === 'source' && path === primary()) {
      history.pushState(null, '', '#' + button.textContent.toLowerCase());
      lastURL = location.href;
    }
    showFile(path, button.textContent);
  };
}
window.addEventListener('hashchange', () => {
  const hash = location.hash;
  const target = destination(hash);
  if (document.querySelector('dialog[open]')) { history.replaceState(null, '', lastURL); return; }
  if (changes.size && target.item !== current) {
    history.replaceState(null, '', lastURL);
    guard(() => { history.replaceState(null, '', hash); display(hash); });
  } else display(hash);
});
window.addEventListener('beforeunload', event => {
  if (changes.size) { event.preventDefault(); event.returnValue = true; }
});
display(location.hash);
