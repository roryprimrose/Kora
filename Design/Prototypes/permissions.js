// Offline examples only. A rule contains an origin and path, never the supplied query.
(() => {
  const byId = id => document.getElementById(id);
  const groups = byId('permission-groups');
  const search = byId('permission-search');
  const filter = byId('permission-filter');
  const matches = byId('permission-matches');
  const feedback = byId('permission-feedback');
  const removal = byId('remove-permission');
  const review = byId('rule-review');
  const address = byId('website-address');
  const decisions = byId('rule-decision');
  const exact = byId('specific-path').querySelector('input');
  const tabs = [...byId('file-fields').querySelectorAll('[role=tab]')];
  const filePath = byId('file-path');
  const folderPath = byId('folder-path');
  const picker = byId('path-picker');
  const options = byId('picker-options');
  const fileAccess = byId('file-access');
  const programPath = byId('program-path');
  const programFilter = byId('program-file-type');
  const args = byId('argument-list');
  const add = review.querySelector('.action');
  let editing = null;
  const scriptFields = byId('script-fields');
  const scriptLabel = scriptFields.querySelector('input');
  const panel = byId('permission-document');
  const panelToggle = byId('script-panel-toggle');
  let scriptOpener;
  const displayName = rule => rule.values?.length
    ? [rule.name, ...rule.values].map(quoteTerm).join(' ') : rule.label || rule.name;
  const sections = [
    ['Websites', 'website', 'Add website'],
    ['Files and folders', 'file', 'Add file or folder'],
    ['Programs', 'program', 'Add program'],
    ['Scripts', 'script']
  ];
  const locations = {
    File: ['D:\\Work\\Atlas\\Project.md', 'D:\\Work\\Atlas\\Budget.xlsx', 'D:\\Work\\Atlas\\Notes\\Plan.txt'],
    Folder: ['D:\\Work\\Atlas\\Reports', 'D:\\Work\\Atlas\\Notes'],
    Program: ['C:\\Tools\\Reports\\Render.exe', 'C:\\Tools\\Reports\\Chart.exe', 'C:\\Tools\\Archive\\Export.exe']
  };

  function parseAddress(value) {
    const text = value.trim().split('?', 1)[0];
    if (!/^https?:\/\/[^/]+/i.test(text) || /[\s\\#*@]|%(?:2f|5c|2e)|\/\.{1,2}(?:\/|$)/i.test(text)) return null;
    if (!URL.canParse(text)) return null;
    const url = new URL(text);
    const file = /^.+\.[a-z][a-z0-9]*$/i.test(url.pathname.split('/').at(-1));
    return { origin: url.origin, path: url.pathname, file };
  }

  function covers(rule, candidate) {
    return rule.origin === candidate.origin && (candidate.path === rule.path ||
      (rule.tree && candidate.path.startsWith(rule.path === '/' ? '/' : rule.path + '/')));
  }

  function website(parsed, state, onlyPath = false) {
    const tree = !parsed.file && !onlyPath;
    const path = tree ? parsed.path.replace(/\/$/, '') || '/' : parsed.path;
    const name = parsed.origin + path;
    const coverage = tree ? (path === '/' ? 'All paths' : 'This path and subpaths') : parsed.file ? 'This file only' : 'This path only';
    return { group: 'Websites', name, state, origin: parsed.origin, path, tree, file: parsed.file,
      scope: `Model requests · ${coverage} · Any query or none`,
      detail: 'Only this site, with the same HTTP or HTTPS and port. Subdomains aren’t included.' };
  }

  // Syntax only. The offline example never resolves, opens or checks a real path.
  function localPath(value, folder) {
    const path = value.replaceAll('/', '\\');
    if (!/^[a-z]:\\/i.test(path) || path.length > 32767) return null;
    const parts = path.slice(3).split('\\');
    if (folder && parts.at(-1) === '') parts.pop();
    if (!parts.length || parts.some(part => !part || part.length > 255 || /[\x00-\x1f<>:"|?*]|[. ]$/.test(part)
        || /^(?:con|prn|aux|nul|conin\$|conout\$|com[0-9¹²³]|lpt[0-9¹²³])$/i.test(part.split('.')[0].trimEnd()))) return null;
    return path[0].toUpperCase() + ':\\' + parts.join('\\');
  }

  function fileRule(name, folder, access, state) {
    const [allow, block] = {
      Read: ['read', 'reading'],
      Write: ['write to', 'writing to'],
      Delete: ['delete', 'deleting']
    }[access];
    const action = state === 'Allowed' ? `Allow the model to ${allow}` : `Block the model from ${block}`;
    const target = !folder ? `the file “${name}”`
      : access === 'Delete' ? `the folder “${name}” and everything in it` : `files in “${name}” and its subfolders`;
    return { group: 'Files and folders', name, state, folder, access,
      scope: `Model requests · ${access} · ${folder ? 'Folder and contents' : 'This file only'}`,
      detail: `${action} ${target} in any chat.` };
  }

  // Windows command-line display only. Double backslashes before literal and closing quotes.
  function quoteTerm(value) {
    if (value && !/[\s"]/.test(value)) return value;
    let quoted = '"';
    let slashes = 0;
    for (const character of value) {
      if (character === '\\') {
        slashes++;
        continue;
      }
      quoted += '\\'.repeat(character === '"' ? slashes * 2 + 1 : slashes) + character;
      slashes = 0;
    }
    return quoted + '\\'.repeat(slashes * 2) + '"';
  }

  function program(name, values, state) {
    return { group: 'Programs', name, state, values,
      scope: `Model requests · Run · ${values.length ? 'Only these arguments' : 'Any arguments'}`,
      detail: state === 'Blocked' ? 'Block the model from starting this program with matching arguments.'
        : 'Allow the model to start this program as shown. It runs with your Windows access and could change files or contact websites.' };
  }

  function sameArguments(item, rule) {
    return item.values.length === rule.values.length && item.values.every((value, index) => value === rule.values[index]);
  }

  function unchanged(item, rule) {
    return item.state === rule.state && item.name === rule.name && (item.label || item.name) === (rule.label || rule.name)
      && item.tree === rule.tree && item.folder === rule.folder && item.access === rule.access
      && (!item.values || sameArguments(item, rule));
  }

  function overlaps(item, rule) {
    if (item.group !== rule.group) return false;
    if (rule.script) return item.script === rule.script;
    if (rule.origin) return covers(item, rule) || covers(rule, item);
    const saved = item.name.toUpperCase();
    const proposed = rule.name.toUpperCase();
    if (rule.group === 'Programs') return saved === proposed &&
      (!item.values.length || !rule.values.length || sameArguments(item, rule));
    return item.access === rule.access &&
      (saved === proposed || item.folder && proposed.startsWith(saved + '\\') ||
        rule.folder && saved.startsWith(proposed + '\\'));
  }

  const describe = rule => `${rule.state} · ${displayName(rule)}\n${rule.scope}`;

  const notes = { group: 'Scripts', name: 'Count notes', state: 'Allowed', example: 'script',
    scope: 'Exact script · On-device model',
    detail: 'Count text files in Notes and its subfolders, grouped by folder.',
    script: String.raw`# Count notes by folder without reading their contents.
$root = 'D:\Work\Notes'
$files = @(
    Get-ChildItem -LiteralPath $root -Filter '*.txt' -File -Recurse -ErrorAction Stop
)

function Get-NoteSummary {
    param (
        [string] $Folder,
        [System.IO.FileInfo[]] $Notes
    )

    $lastChange = $Notes |
        Sort-Object LastWriteTimeUtc -Descending |
        Select-Object -First 1

    $sizes = $Notes |
        Measure-Object -Property Length -Sum

    [pscustomobject]@{
        Folder = $Folder
        Notes = $Notes.Count
        Bytes = $sizes.Sum
        LastChange = $lastChange.LastWriteTime
    }
}

$byFolder = @(
    $files |
        Group-Object DirectoryName |
        Sort-Object Name |
        ForEach-Object {
            Get-NoteSummary -Folder $_.Name -Notes $_.Group
        }
)

if ($byFolder.Count -eq 0) {
    'No text notes found.'
} else {
    $byFolder | Format-Table Folder, Notes, Bytes, LastChange
}

'Total notes: {0}' -f $files.Count` };
  const budget = { group: 'Scripts', name: 'Update budget', state: 'Blocked',
    scope: 'Exact script · Claude',
    detail: 'Update the budget total using the supplied expenses.',
    script: '$budget.Total = ($expenses | Measure-Object -Property Amount -Sum).Sum' };
  const rules = [
    { ...website(parseAddress('https://docs.example.org/atlas'), 'Allowed'), example: 'path' },
    { ...website(parseAddress('https://reports.example.org/weekly.pdf'), 'Blocked'), example: 'file' },
    fileRule(locations.Folder[1], true, 'Read', 'Allowed'),
    fileRule(locations.File[1], false, 'Write', 'Blocked'),
    program(locations.Program[1], [], 'Allowed'),
    { ...program(locations.Program[2], ['--report', 'Quarterly summary'], 'Blocked'), example: 'program' },
    notes, budget
  ];

  function checkAddress(rule) {
    const label = document.createElement('label');
    const input = document.createElement('input');
    input.autocomplete = 'off';
    input.spellcheck = false;
    input.placeholder = rule.name + (rule.tree ? '/start' : '') + '?view=short';
    const answer = document.createElement('output');
    input.oninput = () => {
      const candidate = parseAddress(input.value);
      const matchesRule = candidate && covers(rule, candidate);
      input.dataset.match = !input.value ? '' : matchesRule ? 'yes' : 'no';
      answer.textContent = !input.value ? '' : !candidate ? 'Enter a full HTTP or HTTPS address.'
        : matchesRule ? 'Matches this rule' : 'Outside this rule';
    };
    input.onblur = () => {
      input.value = input.value.split('?', 1)[0];
      input.oninput();
    };
    label.append('Check a sample address', input, answer);
    return label;
  }

  function remove(rule) {
    const [target, consequence] = removal.querySelectorAll('p');
    target.textContent = `All chats on this device\n${describe(rule)}`;
    consequence.textContent = (rule.state === 'Blocked' ? 'This will lift the block, not allow access.' : 'This will end the saved approval.')
      + ' Kora will ask again if needed.' + (rule.script ? ' This also removes the saved script, model and purpose.' : '');
    removal.querySelector('.action').onclick = () => {
      removal.close();
      const index = rules.indexOf(rule);
      rules.splice(index, 1);
      render();
      feedback.hidden = false;
      feedback.querySelector('span').textContent = `Removed ${displayName(rule)} from this example.`;
      const undo = feedback.querySelector('button');
      undo.hidden = false;
      undo.onclick = () => {
        rules.splice(index, 0, rule);
        reset(rule);
      };
      undo.focus();
    };
    removal.showModal();
  }

  function scriptEffect(rule) {
    return rule.state === 'Allowed'
      ? 'This exact script can perform its actions without separate resource prompts. The model and other scripts get no new access. Blocks, privacy, sign-in and protected actions still apply.'
      : 'This exact script cannot run. The block does not give the model or other scripts any access.';
  }

  function hideScript(restoreFocus = true) {
    if (!scriptOpener) return;
    panel.hidden = panelToggle.hidden = true;
    scriptOpener.removeAttribute('aria-current');
    if (restoreFocus) {
      scriptOpener.focus({ preventScroll: true });
      scriptOpener.scrollIntoView({ block: 'nearest' });
    }
    scriptOpener = null;
  }
  panelToggle.onclick = panel.querySelector('.tool').onclick = () => hideScript();
  panel.onkeydown = event => {
    if (event.key === 'Escape') hideScript();
  };

  function showScript(rule, opener) {
    scriptOpener?.removeAttribute('aria-current');
    scriptOpener = opener;
    opener.setAttribute('aria-current', 'true');
    panel.hidden = panelToggle.hidden = false;
    if (opener.offsetWidth) opener.scrollIntoView({ block: 'nearest' });
    panel.querySelector('.doc-tab b').textContent = displayName(rule);
    const close = panel.querySelector('.doc-tab .tool');
    close.title = `Close ${displayName(rule)}`;
    close.setAttribute('aria-label', close.title);
    panel.querySelector('strong').textContent = `${rule.state} · All chats on this device`;
    panel.querySelector('p').textContent = `Original: ${rule.name} · ${rule.scope}\n${rule.detail}\n${scriptEffect(rule)}`;
    panel.querySelector('code').textContent = rule.script;
    panel.querySelector('footer span:last-child').textContent = `${rule.script.split('\n').length} lines`;
    panel.querySelector('.edit-script').onclick = () => openReview('script', 'Edit permission', rule);
    panel.querySelector('.remove-rule').onclick = () => remove(rule);
    const source = panel.querySelector('article');
    source.scrollTop = 0;
    source.focus({ preventScroll: true });
    panel.scrollIntoView({ block: 'nearest' });
  }

  function row(rule, type) {
    const wrapper = byId('permission-row').content.firstElementChild.cloneNode(true);
    const item = wrapper.querySelector('details');
    item.querySelector('b').textContent = displayName(rule);
    if (rule.values) item.querySelector('b').className = 'command-preview';
    item.querySelector('.meta').textContent = rule.scope;
    const state = item.querySelector('.decision');
    state.textContent = rule.state;
    state.classList.add(rule.state === 'Allowed' ? 'green' : 'amber');
    if (rule.script) {
      const open = document.createElement('button');
      open.className = 'permission-script';
      open.setAttribute('aria-controls', panel.id);
      open.title = `View script: ${displayName(rule)}`;
      open.append(...item.querySelector('summary').children);
      open.querySelector('use').setAttribute('href', '#terminal');
      open.onclick = () => showScript(rule, open);
      item.replaceWith(open);
    } else {
      const detail = item.querySelector('p');
      detail.textContent = `${rule.detail}\nAll chats on this device · Until removed`;
      if (rule.origin) detail.after(checkAddress(rule));
      const button = item.querySelector('.remove-rule');
      button.setAttribute('aria-label', `Remove ${displayName(rule)}`);
      button.onclick = () => remove(rule);
    }
    const edit = wrapper.querySelector('.edit-rule');
    edit.title = `Edit ${displayName(rule)}`;
    edit.setAttribute('aria-label', `${edit.title} · ${rule.scope}`);
    edit.onclick = () => {
      edit.focus({ preventScroll: true });
      openReview(type, 'Edit permission', rule);
    };
    return wrapper;
  }

  function render(selected, edited = false) {
    const reading = !!scriptOpener;
    hideScript(false);
    const term = search.value.trim().toLowerCase();
    const decision = filter.querySelector(':checked').value;
    const visible = rules.filter(rule => (!decision || rule.state === decision)
      && [rule.group, rule.name, describe(rule), ...(rule.values ?? [])].some(part => part.toLowerCase().includes(term)));
    matches.hidden = !term && !decision;
    const filters = [decision, term && `“${term}”`].filter(Boolean);
    matches.querySelector('span').textContent = `${visible.length ? 'Showing' : 'No matches for'} ${filters.join(' · ')}`;
    groups.replaceChildren();
    let focus;
    for (const [group, type, label] of sections) {
      const items = visible.filter(rule => rule.group === group);
      if (!items.length && !label) continue;
      const header = byId('permission-group').content.firstElementChild.cloneNode(true);
      const button = header.querySelector('button');
      if (label) {
        button.title = label;
        button.dataset.type = type;
        button.setAttribute('aria-label', label);
        button.onclick = () => {
          button.focus({ preventScroll: true });
          openReview(type, label);
        };
      } else button.remove();
      const count = document.createElement('span');
      count.className = 'count';
      count.textContent = items.length;
      header.querySelector('h2').append(group, count);
      groups.append(header);
      for (const rule of items) {
        const item = row(rule, type);
        groups.append(item);
        if (rule === selected) {
          if (!rule.script) item.querySelector('details').open = true;
          focus = item.querySelector(edited ? '.edit-rule' : rule.script ? '.permission-script' : 'summary');
        }
      }
    }
    const allowed = visible.filter(rule => rule.state === 'Allowed').length;
    byId('permission-count').textContent = rules.length
      ? `${visible.length} of ${rules.length} permissions · ${allowed} allowed · ${visible.length - allowed} blocked`
      : 'No saved permissions. Use + to add a rule or reload the examples.';
    if (selected?.script && focus && (!edited || reading)) {
      showScript(selected, focus.closest('.permission-item').querySelector('.permission-script'));
      return;
    }
    if (edited) {
      feedback.hidden = false;
      feedback.querySelector('button').hidden = true;
      feedback.querySelector('span').textContent = focus ? `Saved changes to ${displayName(selected)}.`
        : 'Changes saved. This permission no longer matches your filters.';
      focus ??= matches.querySelector('button');
    }
    focus?.focus();
  }

  function summary(rule) {
    if (rule.origin) {
      const coverage = rule.tree ? rule.path === '/' ? 'Every page on this site' : 'This address and the pages below it'
        : rule.file ? 'Only this file' : 'Only this address';
      return `${rule.state} · ${rule.name}\n${coverage}. Anything after “?” is optional. No other sites or ports.`;
    }
    if (rule.script) return `${rule.state} · ${displayName(rule)}\n${scriptEffect(rule)} Nothing runs now.`;
    return rule.access ? rule.detail : `${describe(rule)}\n${rule.detail}`;
  }

  function conflict(rule) {
    return rules.some(item => item !== editing && overlaps(item, rule))
      ? `This overlaps a saved rule. Check ${rule.group} or choose a different scope.` : '';
  }

  // Size the centred dialog for the tallest choice so switching segments never moves the controls.
  function sizeOutcomes(rule) {
    const sizes = byId('scope-sizes');
    sizes.replaceChildren();
    if (!rule) return;
    for (const { value: state } of decisions.querySelectorAll('input')) {
      const choices = rule.access
        ? Array.from(fileAccess.querySelectorAll('input'), input => fileRule(rule.name, rule.folder, input.value, state))
        : [rule.values ? program(rule.name, rule.values, state) : { ...rule, state }];
      for (const choice of choices) {
        if (choice.access === rule.access && choice.state === rule.state) continue;
        const slot = document.createElement('div');
        const text = document.createElement('div');
        text.className = 'scope-summary';
        text.textContent = summary(choice);
        const message = document.createElement('p');
        message.textContent = conflict(choice);
        slot.append(text, message);
        sizes.append(slot);
      }
    }
  }

  function preview() {
    let rule, error = '';
    const state = decisions.querySelector(':checked').value;
    if (review.dataset.type === 'website') {
      const parsed = parseAddress(address.value);
      byId('specific-path').hidden = !parsed || parsed.file;
      if (parsed) rule = website(parsed, state, exact.checked);
      else if (address.value) error = 'Enter an HTTP or HTTPS address without credentials, wildcards, relative segments or a fragment.';
    } else if (review.dataset.type === 'file') {
      const folder = !byId('folder-panel').hidden;
      const input = folder ? folderPath : filePath;
      const path = localPath(input.value, folder);
      input.setAttribute('aria-invalid', String(!!input.value && !path));
      if (path) rule = fileRule(path, folder, fileAccess.querySelector(':checked').value, state);
      else if (input.value) error = `Enter a full local ${folder ? 'folder' : 'file'} path like ${input.placeholder}. Use a drive letter and valid names, not shortcuts like “..” or wildcards.`;
    } else if (review.dataset.type === 'script') {
      const label = scriptLabel.value.trim();
      if (!label) error = 'Enter a name for this permission.';
      scriptLabel.setAttribute('aria-invalid', String(!label));
      rule = { ...editing, label, state };
    } else {
      const values = Array.from(args.querySelectorAll('input'), input => {
        const invalid = !input.value.trim();
        input.setAttribute('aria-invalid', String(invalid));
        if (invalid) error = 'Enter a value in each argument row or remove the empty row.';
        return input.value;
      });
      const path = localPath(programPath.value, false);
      const valid = path && /[^\\]\.(exe|com)$/i.test(path);
      const invalid = !!programPath.value && !valid;
      programPath.setAttribute('aria-invalid', String(invalid));
      if (invalid) error = 'Enter the full local path to an .exe or .com file. Put arguments in separate rows below.';
      if (valid && !error) rule = program(path, values, state);
    }
    if (rule && !error) error = conflict(rule);
    byId('rule-scope').textContent = rule ? summary(rule) : '';
    sizeOutcomes(rule);
    byId('rule-error').textContent = error;
    address.setAttribute('aria-invalid', String(review.dataset.type === 'website' && !!error));
    add.disabled = !rule || !!error || !!editing && unchanged(editing, rule);
    return rule;
  }

  function pickerTarget() {
    if (review.dataset.type === 'program') return { input: programPath, kind: 'Program' };
    return byId('folder-panel').hidden ? { input: filePath, kind: 'File' } : { input: folderPath, kind: 'Folder' };
  }

  function showPicker(open) {
    const { input, kind } = pickerTarget();
    picker.hidden = !open;
    byId('rule-editor').hidden = open;
    review.setAttribute('aria-labelledby', open ? 'picker-heading' : 'rule-heading');
    add.textContent = open ? `Choose ${kind.toLowerCase()}` : editing ? 'Save changes' : 'Add rule';
    if (!open) {
      preview();
      input.nextElementSibling.focus();
      return;
    }
    byId('picker-heading').textContent = kind === 'Program' ? 'Choose a program' : `Choose a sample ${kind.toLowerCase()}`;
    byId('program-filter').hidden = kind !== 'Program';
    programFilter.value = 'executable';
    showLocations(kind);
    if (kind === 'Program') programFilter.focus();
    else options.querySelector('input').focus();
  }

  function showLocations(kind) {
    options.replaceChildren();
    const paths = kind === 'Program' && programFilter.value === 'all'
      ? [...locations.Program, 'C:\\Tools\\Reports\\Readme.txt', 'C:\\Tools\\Reports\\Chart.config'] : locations[kind];
    for (const path of paths) {
      const label = document.createElement('label');
      const radio = document.createElement('input');
      radio.type = 'radio';
      radio.name = 'sample-path';
      radio.value = path;
      label.append(radio, path);
      options.append(label);
    }
    add.disabled = true;
  }
  programFilter.onchange = () => showLocations('Program');
  for (const button of review.querySelectorAll('.path-entry button')) button.onclick = () => showPicker(true);

  function selectTab(selected) {
    for (const tab of tabs) {
      tab.setAttribute('aria-selected', String(tab === selected));
      tab.tabIndex = tab === selected ? 0 : -1;
      byId(tab.getAttribute('aria-controls')).hidden = tab !== selected;
    }
  }
  for (const tab of tabs) {
    tab.onclick = () => {
      selectTab(tab);
      tab.focus();
      preview();
    };
    tab.onkeydown = event => {
      if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) return;
      event.preventDefault();
      const next = event.key === 'Home' ? tabs[0] : event.key === 'End' ? tabs[1] : tabs.find(other => other !== tab);
      next.click();
    };
  }

  function openReview(type, label, original = null) {
    editing = original;
    review.dataset.type = type;
    byId('rule-heading').textContent = label;
    byId('rule-lifetime').textContent = `${original?.script ? 'Exact script' : 'Direct model requests'} · All chats on this device · Until removed`;
    add.textContent = editing ? 'Save changes' : 'Add rule';
    for (const fields of review.querySelectorAll('[id$="-fields"]')) fields.hidden = fields.id !== `${type}-fields`;
    decisions.querySelector(`[value="${original?.state ?? 'Allowed'}"]`).checked = true;
    fileAccess.querySelector(`[value="${original?.access ?? 'Read'}"]`).checked = true;
    selectTab(tabs[original?.folder ? 1 : 0]);
    filePath.value = original?.folder === false ? original.name : '';
    folderPath.value = original?.folder ? original.name : '';
    address.value = original?.origin ? original.name : '';
    if (original?.tree && parseAddress(original.name).file) address.value += '/';
    exact.checked = !!original?.origin && !original.tree && !original.file;
    byId('website-examples').open = false;
    args.replaceChildren();
    programPath.value = '';
    if (original?.values) {
      programPath.value = original.name;
      for (const value of original.values) appendArgument(value);
      numberArguments();
    }
    if (original?.script) {
      scriptLabel.value = displayName(original);
      scriptFields.querySelector('p').textContent = `Original: ${original.name} · ${original.scope}\nModel’s purpose: ${original.detail}\nOnly the name and decision can change. Different code needs a new review.`;
    }
    preview();
    review.showModal();
  }

  function numberArguments() {
    Array.from(args.children).forEach((line, index) => {
      line.firstChild.textContent = `${index + 1}.`;
      line.querySelector('input').setAttribute('aria-label', `Argument ${index + 1}`);
      line.querySelector('button').setAttribute('aria-label', `Remove argument ${index + 1}`);
    });
  }
  const addArgument = byId('add-argument');
  function appendArgument(value) {
    const line = document.createElement('div');
    const input = document.createElement('input');
    input.value = value;
    input.setAttribute('aria-describedby', 'rule-error');
    input.autocomplete = 'off';
    input.spellcheck = false;
    const button = document.createElement('button');
    button.textContent = 'Remove';
    button.onclick = () => {
      line.remove();
      numberArguments();
      preview();
      addArgument.focus();
    };
    line.append(document.createElement('span'), input, button);
    args.append(line);
    return input;
  }
  addArgument.onclick = () => {
    const input = appendArgument('');
    numberArguments();
    preview();
    input.focus();
  };
  review.oninput = event => {
    if (!picker.hidden) {
      add.disabled = !options.querySelector(':checked');
      return;
    }
    if (event.target === address && !editing) exact.checked = false;
    preview();
  };
  address.onblur = () => { address.value = address.value.split('?', 1)[0]; };
  add.onclick = () => {
    if (!picker.hidden) {
      const { input } = pickerTarget();
      input.value = options.querySelector(':checked').value;
      showPicker(false);
      input.focus();
      return;
    }
    const rule = preview();
    if (add.disabled) return;
    if (editing) {
      const index = rules.indexOf(editing);
      if (index < 0) {
        byId('rule-error').textContent = 'This permission is no longer saved. Cancel to return to the list.';
        add.disabled = true;
        return;
      }
      rule.example = editing.example;
      rules[index] = rule;
      review.close();
      render(rule, true);
    } else {
      rules.unshift(rule);
      review.close();
      reset(rule);
    }
  };
  for (const dialog of [review, removal]) {
    const cancel = () => {
      if (dialog === review && !picker.hidden) showPicker(false);
      else dialog.close();
    };
    dialog.querySelector('.cancel').onclick = cancel;
    dialog.onkeydown = event => {
      if (event.key === 'Escape') {
        event.preventDefault();
        cancel();
      }
    };
  }
  review.onclose = () => {
    if (review.open) return;
    if (!picker.hidden) showPicker(false);
    editing = null;
    filePath.value = folderPath.value = programPath.value = '';
    address.value = '';
    args.replaceChildren();
    scriptLabel.value = '';
    scriptFields.querySelector('p').textContent = '';
    byId('rule-scope').textContent = '';
    byId('scope-sizes').replaceChildren();
    if (['#permissions-website', '#permissions-files'].includes(location.hash)) history.replaceState(null, '', '#permissions');
  };
  search.oninput = filter.onchange = () => {
    if (feedback.querySelector('button').hidden) feedback.hidden = true;
    render();
  };
  function reset(selected) {
    feedback.hidden = true;
    search.value = '';
    filter.querySelector('[value=""]').checked = true;
    render(selected);
  }
  matches.querySelector('button').onclick = () => {
    reset();
    filter.querySelector(':checked').focus();
  };
  function navigate() {
    hideScript(false);
    if (review.open) review.close();
    if (removal.open) removal.close();
    if (!byId(location.hash.slice(1))?.classList.contains('permission-state')) return;
    if (location.hash === '#permissions-blocked') {
      search.value = '';
      filter.querySelector('[value="Blocked"]').checked = true;
      render();
    } else {
      reset(rules.find(rule => rule.example && location.hash === '#permissions-' + rule.example));
      if (location.hash === '#permissions-website') groups.querySelector('[data-type="website"]').click();
      if (location.hash === '#permissions-files') groups.querySelector('[data-type="file"]').click();
    }
  }
  window.addEventListener('hashchange', navigate);
  const report = byId('report-review');
  report.addEventListener('close', () => {
    if (report.returnValue !== 'always') return;
    rules.unshift({ group: 'Scripts', name: 'Count reports', state: 'Allowed', example: 'report',
      scope: 'Exact script · On-device model', detail: 'Count PDF files in Reports and its subfolders.',
      script: report.querySelector('pre').textContent });
    location.hash = 'permissions-report';
  });
  // Let the browser activate the initial fragment before focusing its row or document.
  window.addEventListener('load', () => requestAnimationFrame(() => {
    navigate();
    if (location.hash === '#permissions' && new URLSearchParams(location.search).get('edit') === 'website') {
      groups.querySelector('.edit-rule').click();
    }
  }));
})();
