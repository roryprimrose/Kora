// Offline design study. All addresses, inventories, accounts and permissions are examples.
const mcpWorkspace = (() => {
  const list = document.querySelector('#mcp-list');
  const search = document.querySelector('#mcp-search');
  const refresh = document.querySelector('#mcp-refresh');
  const simulation = document.querySelector('#mcp-simulation');
  const fail = simulation.querySelector('input');
  let uncertainSignOut = parameters.get('signout') === 'uncertain';
  const dialog = document.querySelector('#mcp-dialog');
  const totals = document.querySelector('.totals');
  const compact = document.querySelector('#servers .use');
  const kinds = ['Tools', 'Resources', 'Resource templates', 'Prompts'];
  const catalogue = [
    ['Tools', 'search_issues', 'Find issues by keyword and project.'],
    ['Tools', 'get_build', 'Read the status of one build.'],
    ['Resources', 'Release calendar', 'Read scheduled release dates.'],
    ['Resource templates', 'Project notes', 'Read the notes for a project ID.'],
    ['Prompts', 'Summarise changes', 'Preview a release summary template.']
  ];
  const localTools = builtInTools.map(([, label, description]) => ['Tools', label, description]);
  const device = 'Work account · Alex (sample)';
  const hasSavedSignIn = s => ['signed', 'expired'].includes(s.access);
  const account = s => s.access === 'local' ? 'On this device' : s.access === 'public' ? 'Public access' : device;
  const entry = (id, name, connection, access, inventory = [], allowed = [], enabled = true) =>
    ({ id, name, ...(typeof connection === 'string' ? { url: connection } : { program: connection }),
      access, inventory, grants: new Set(allowed), enabled });
  const exampleProgram = {
    command: 'C:\\Installed\\Reference\\server.exe', args: ['--stdio'],
    cwd: 'C:\\ReferenceWorkspace', env: { LANG: 'en-US' }
  };
  const launchWarning = 'Saving doesn’t run anything. This program would run with your Windows permissions, without a sandbox. It could change files, use the network or start other programs. Starting it and stopping the original process each need separate, one-time approval.';
  const builtin = entry('builtin-kora', 'Kora', '', 'local', localTools,
    ['Read clipboard text', 'List displays', 'List Windows services', 'application.get_version'], !off.has('builtin-kora'));
  const files = [
    { id: 'host', owner: 'Built-in', path: 'Built-in · On this device', included: true, servers: [builtin] },
    { id: 'owned', owner: 'Kora', path: '%APPDATA%\\Kora\\Mcp\\mcp.json', included: true, servers: [
      entry('engineering', 'Engineering', 'https://engineering.example/mcp', 'signed', catalogue, ['search_issues', 'Release calendar']),
      entry('library', 'Reference library', 'https://public.example/library', 'public', catalogue.slice(2), ['Project notes']),
      entry('program', 'Local reference', exampleProgram, 'program', [], [], false)
    ] },
    { id: 'team', owner: 'User', path: serverFiles[0], included: true, servers: [
      entry('team-tools', 'Engineering', 'https://team.example/mcp', 'expired', catalogue, ['get_build']),
      entry('planning', 'Planning', 'https://planning.example/mcp', 'required'),
      entry('archive', 'Archive', 'https://public.example/archive', 'public', catalogue.slice(2), ['Release calendar'], false)
    ] },
    { id: 'shared', owner: 'User', path: 'D:\\Work\\Shared\\services.json', included: false, unreadable: true, servers: [] },
    { id: 'editor', owner: 'User', path: 'D:\\Projects\\Atlas\\.vscode\\mcp.json', included: false, detected: true, servers: [
      entry('atlas', 'Atlas docs', 'https://public.example/atlas', 'unknown', [], [], false)
    ] }
  ];
  const collapsed = new Set();
  // Pin the sample to the original entry, not another Engineering server or an edited replacement.
  const owned = files.find(file => file.id === 'owned');
  const engineering = owned.servers.find(server => server.id === 'engineering');
  let expanded, filter = '', next = 1;
  const pathOf = (file, server) => `${server.name} · ${file.path}`;
  const writable = file => file.owner !== 'Built-in' && !file.detected && !file.unreadable;
  const editableFiles = () => files.filter(file => file.owner === 'User' && writable(file));
  const accessLabel = {
    local: 'Built-in · Read-only', program: 'Local program', public: 'Public · No sign-in needed', signed: 'Signed in',
    expired: 'Sign-in expired', required: 'Sign-in required', unknown: 'Access not checked', uncertain: 'Sign-out not confirmed'
  };
  function block(file, server) {
    if (server.access === 'uncertain') return 'Kora couldn’t confirm sign-out, so it kept the server. Choose Refresh to check the account before removing it.';
    if (!file.included) return 'Turn on the file to use this server.';
    if (!server.enabled) return 'Turn on this server to use its capabilities.';
    if (server.access === 'expired') return 'Your sign-in expired. Choose Sign in to restore access.';
    if (server.access === 'required') return 'Sign in to review capabilities.';
    if (server.access === 'unknown') return 'Choose Check access to see if you need to sign in.';
    return '';
  }

  function button(label, run, key, className, symbol) {
    const control = element('button', label, className);
    control.type = 'button';
    if (key) control.dataset.key = key;
    if (symbol) control.prepend(icon(symbol));
    control.onclick = run;
    return control;
  }
  function switchFor(label, checked, run, key) {
    const control = button('', run, key, 'use');
    control.setAttribute('role', 'switch');
    control.setAttribute('aria-checked', String(checked));
    control.setAttribute('aria-label', label);
    control.title = label;
    return control;
  }
  function select(label, options, value) {
    const input = element('select');
    input.setAttribute('aria-label', label);
    for (const [id, text] of options) input.add(new Option(text, id));
    input.value = value;
    return input;
  }
  function focus(key) {
    const target = list.querySelector(`[data-key="${CSS.escape(key)}"]`);
    (target ?? refresh).focus();
  }
  function modal(title, ...content) {
    const heading = element('h2', title);
    heading.id = 'mcp-title';
    const error = element('p');
    error.setAttribute('role', 'alert');
    const actions = element('div', '', 'dialog-actions');
    dialog.replaceChildren(heading, ...content, error, actions);
    if (!dialog.open) dialog.showModal();
    return { actions, error };
  }
  const cancel = () => button('Cancel', () => dialog.close('cancel'));
  function signOut(server) {
    server.access = 'required';
  }
  function review(title, target, effect, action, apply, key, { back, signOutFirst, onReturn } = {}) {
    const { actions, error } = modal(title, element('p', target, 'blue'), element('p', effect),
      element('small', 'Offline example only. No files, accounts or permissions change outside this page.', 'quiet'));
    if (back) actions.append(button('Back', back));
    actions.append(cancel(), button(action, () => {
      if (fail.checked) {
        fail.checked = false;
        error.textContent = signOutFirst
          ? 'Sign-out failed. The server and its saved sign-in are unchanged. Choose Remove server to retry sign-out or Cancel to keep it.'
          : `The example rejected this change. Nothing was applied. Choose ${action} to try the successful case or Cancel to leave.`;
        return;
      }
      dialog.close();
      if (signOutFirst) {
        if (uncertainSignOut) {
          uncertainSignOut = false;
          signOutFirst.access = 'uncertain';
          search.value = '';
          render();
          focus(signOutFirst.id);
          return;
        }
        signOut(signOutFirst);
      }
      apply();
      if (onReturn) { onReturn(); return; }
      render();
      if (refresh.hidden) compact.focus();
      else focus(key);
    }, '', 'primary'));
    actions.querySelector('button').focus();
  }
  function gate(file, server) {
    const on = server ? server.enabled : file.included;
    const noun = server ? 'server' : 'file';
    const target = server ? pathOf(file, server) : file.path;
    review(`Turn ${on ? 'off' : 'on'} this ${noun}?`, target,
      `${server ? 'Only this server' : `All ${file.servers.length} servers in this file`} ${on
        ? 'will be blocked. Saved permissions and sign-ins stay in place.'
        : 'can use enabled items again when access is current.'} This does not connect, sign you in or enable other items.`,
      on ? 'Turn off' : 'Turn on', () => {
        if (server) server.enabled = !on;
        else file.included = !on;
        if (server === builtin) {
          if (on) off.add(server.id); else off.delete(server.id);
          compact.setAttribute('aria-checked', String(!on));
        }
      }, `use-${server?.id ?? file.id}`);
  }
  compact.onclick = () => gate(files[0], builtin);

  function accessAction(file, server, key) {
    if (server.access === 'signed') {
      return button('Sign out', () => review('Sign out of this server?', `${pathOf(file, server)}\n${device}`,
        'Remove only this server’s saved sign-in from this device. Your browser and provider stay signed in. Saved permissions stay blocked until you sign in with this account.',
        'Sign out', () => signOut(server), server.id), key, 'mcp-action');
    }
    if (!file.included || !server.enabled || !server.url) return;
    const target = `${pathOf(file, server)}\n${server.url}`;
    function action(label, effect, apply, confirm = label) {
      return button(label, () => review(`${label} · ${server.name}`, target, effect, confirm, apply, server.id), key, 'mcp-action');
    }
    if (server.access === 'unknown') {
      return action('Check access', 'Check this address without credentials, messages or tool calls. Public access lasts only until restart or a configuration change.',
        () => { server.access = server.url.startsWith('https://public.example/') ? 'public' : 'required'; }, 'Check this address');
    }
    if (['expired', 'required'].includes(server.access)) {
      return action('Sign in',
        `Example Identity · ${device}\nAllow this service to identify your account and request read access. This does not grant any capability. In Kora you would finish in a browser.`, () => {
          server.access = 'signed';
        }, 'Simulate browser sign-in');
    }
  }

  function reviewCapability(file, server, [kind, name, description], onReturn) {
    const allowed = server.grants.has(name);
    if (server === builtin) {
      review(`Turn ${allowed ? 'off' : 'on'} “${name}”?`, `Built-in · Kora\n${description}`,
        `${allowed ? 'Block' : 'Allow'} this tool across chats on this device. Nothing runs now. Privacy, resource and sharing checks still apply.`,
        allowed ? 'Turn off' : 'Turn on', () => {
          if (allowed) server.grants.delete(name); else server.grants.add(name);
        }, `${server.id}-${name}`);
      return;
    }
    review(`${allowed ? 'Revoke permission for' : 'Allow models to use'} ${name}?`,
      `${pathOf(file, server)}\n${server.url || 'Local Kora tools'} · ${account(server)}\n${kind} · ${name} — ${description}`,
      (allowed ? 'Remove only this model permission on this device. Other capabilities keep their permissions.'
        : 'Allow models to use this version across chats on this device until revoked, only for this server and account or public profile. Approved tool lists can restrict use further. Changes require a new review.') +
        ' This does not approve connections, calls, arguments or sharing results.', allowed ? 'Revoke permission' : 'Allow model use',
      () => { if (allowed) server.grants.delete(name); else server.grants.add(name); }, `${server.id}-${name}`, { onReturn });
  }

  function weeklyTools() {
    if (!owned.servers.includes(engineering)) return { issue: 'Server changed or removed' };
    const issue = !owned.included ? 'File off' : !engineering.enabled ? 'Server off'
      : engineering.access !== 'signed' ? accessLabel[engineering.access] : '';
    const tools = engineering.inventory.filter(([kind]) => kind === 'Tools').map(item => ({
      name: item[1], disabled: !engineering.grants.has(item[1]),
      review: done => reviewCapability(owned, engineering, item, done)
    }));
    return { issue, tools };
  }

  function permissions(details, file, server) {
    const reason = block(file, server);
    if (reason) details.append(element('p', reason, 'gold'));
    if (!server.inventory.length) {
      if (!reason) details.append(element('p', 'No list yet. Choose List capabilities to review what this server offers.', 'mcp-note'),
        button('List capabilities', () => review(`List capabilities · ${server.name}`, `${pathOf(file, server)}\n${server.url}`,
          `${account(server)}\nConnect to request names and descriptions only. This does not grant access, run tools, read resources or retrieve prompts.`,
          'Allow discovery once', () => { server.inventory = catalogue; }, server.id)));
      return;
    }
    const header = element('div', '', 'mcp-filter');
    const choices = [['', 'All kinds'], ...kinds.filter(kind => server.inventory.some(item => item[0] === kind)).map(kind => [kind, kind])];
    const picker = select('Filter capabilities by kind', choices, filter);
    picker.onchange = () => { filter = picker.value; render(); list.querySelector('.mcp-filter select').focus(); };
    header.append(icon('shield'), element('b', server === builtin ? 'Built-in tools' : 'Capability permissions'));
    if (server !== builtin) header.append(picker);
    details.append(header, element('p', server === builtin
      ? 'Turn on a tool to allow it across chats. This doesn’t run it or approve sharing data. Your own chat information needs no tool permission.'
      : 'Enabling an item lets models use it within approved tool lists. Kora still checks each action and what data can be shared.', 'mcp-note'));
    const query = search.value.trim().toLowerCase();
    const matches = server.inventory.filter(item => (!filter || filter === item[0]) &&
      (matchesServer(file, server, query) || item.join(' ').toLowerCase().includes(query)));
    if (!matches.length) details.append(element('p', 'No matches. Clear the search or choose All kinds.', 'mcp-note'));
    for (const kind of kinds) {
      const group = matches.filter(item => item[0] === kind);
      if (!group.length) continue;
      details.append(element('h3', `${kind} · ${group.length}`));
      for (const item of group) {
        const [, name, description] = item;
        const row = element('div', '', 'mcp-item');
        const info = element('span', name);
        info.append(element('small', description));
        const allowed = server.grants.has(name);
        const key = `${server.id}-${name}`;
        const toggle = switchFor(`Allow ${name} · ${pathOf(file, server)}`, allowed,
          () => reviewCapability(file, server, item), key);
        toggle.disabled = !!reason && !allowed;
        row.append(info);
        if (allowed && reason) row.append(element('span', 'Saved · blocked', 'small gold'));
        row.append(toggle);
        details.append(row);
      }
    }
  }

  function showDetails(file, server) {
    const details = element('div', '', 'mcp-details');
    const settings = element('div', '', 'mcp-info');
    const address = element('span', server.program?.command ?? (server.url || 'Provided by Kora. No external account.'));
    address.prepend(element('b', server.program ? 'Local program' : server.url ? 'HTTPS' : 'Read-only'));
    settings.append(address);
    if (server === builtin) {
      const metadata = element('a', 'Tool metadata', 'blue');
      metadata.href = '#builtin-kora';
      settings.append(metadata);
    } else if (server.access === 'uncertain') {
      settings.append(button('Refresh', () => {
        server.access = 'required';
        render();
        focus(server.id);
      }));
    } else if (writable(file)) {
      settings.append(button('Edit', () => editServer(file, server), `edit-${server.id}`, '', 'pencil'),
        button('Remove server', () => removeServer(file, server), '', 'mcp-remove'));
    } else settings.append(element('small', 'Detected automatically. Edit in your code editor.', 'quiet'));
    details.append(settings);
    if (server.program) {
      details.append(element('p', launchWarning, 'gold'),
        element('p', 'This example can’t launch programs or list their capabilities. Choose Edit to inspect the settings.', 'mcp-note'));
      return details;
    }
    if (server.url) {
      const access = element('div', '', 'mcp-info');
      const text = element('span', server.access === 'signed' ? device : server.access === 'public' ? 'No account needed · Public until restart' : accessLabel[server.access]);
      text.prepend(element('b', 'Account'));
      access.append(text);
      const nextAction = accessAction(file, server, `access-${server.id}`);
      if (nextAction) access.append(nextAction);
      details.append(access);
    }
    permissions(details, file, server);
    return details;
  }

  function serverRow(file, server) {
    const article = element('article');
    const row = element('div', '', 'component mcp-server');
    const open = expanded === server.id;
    const expand = button('', () => {
      expanded = open ? null : server.id;
      filter = '';
      render();
      focus(server.id);
    }, server.id, '', 'down');
    expand.setAttribute('aria-expanded', String(open));
    const label = element('span');
    const saved = server.grants.size;
    const count = server.inventory.length ? `${saved} of ${server.inventory.length} allowed` : 'Capabilities not listed';
    const blocked = block(file, server);
    const status = [!file.included ? 'File off' : !server.enabled ? 'Server off' : '', accessLabel[server.access], count,
      saved ? blocked ? 'None ready' : 'Ready for review' : ''].filter(Boolean).join(' · ');
    expand.setAttribute('aria-label', `${pathOf(file, server)} · ${status}`);
    label.append(element('b', server.name), element('small', status, server.access === 'expired' ? 'gold' : ''));
    expand.append(label);
    row.append(expand);
    const nextAction = accessAction(file, server, `quick-${server.id}`);
    if (!open && nextAction) row.append(nextAction);
    row.append(switchFor(`Include ${pathOf(file, server)}`, server.enabled, () => gate(file, server), `use-${server.id}`));
    article.append(row);
    if (open) article.append(showDetails(file, server));
    return article;
  }

  function addButton(file) {
    const add = button('', () => editServer(file), '', '', 'plus');
    add.title = file ? `Add server to ${file.path}` : 'Add server to an existing or new User file';
    add.setAttribute('aria-label', add.title);
    return add;
  }
  function disclosure(id, title, count) {
    const control = button('', () => {
      if (collapsed.has(id)) collapsed.delete(id); else collapsed.add(id);
      render();
      focus(id);
    }, id, '', 'down');
    control.append(element('span', title));
    if (count !== undefined) control.append(element('span', String(count), 'count'));
    control.setAttribute('aria-expanded', String(!collapsed.has(id)));
    return control;
  }
  const matchesServer = (file, s, query) =>
    [file.owner, file.path, s.name, accessLabel[s.access], s.enabled ? 'enabled' : 'disabled'].join(' ').toLowerCase().includes(query);
  function render() {
    const query = search.value.trim().toLowerCase();
    list.replaceChildren(element('p', 'Turn on a server to allow its enabled items. Expand it to manage access. Turning it on doesn’t sign you in or connect.', 'mcp-intro'));
    if (query) {
      const results = element('div', '', 'line mcp-note');
      results.append(element('span', `Filtered by “${search.value.trim()}”`), button('Clear', () => {
        search.value = '';
        render();
        (search.clientWidth ? search : document.querySelector('.compact-search summary')).focus();
      }));
      list.append(results);
    }
    let found = 0;
    for (const owner of ['Built-in', 'Kora', 'User']) {
      const head = element('div', '', 'group-head');
      const group = element('div');
      let count = 0;
      for (const file of files.filter(f => f.owner === owner)) {
        const rows = file.servers.filter(s => matchesServer(file, s, query) ||
          s.inventory.some(item => item.join(' ').toLowerCase().includes(query)));
        if (query && !rows.length && !`${owner} ${file.path}`.toLowerCase().includes(query)) continue;
        count += rows.length;
        if (owner !== 'Built-in') {
          const bar = element('div', '', 'line mcp-file');
          const heading = disclosure(file.id, file.path + (file.detected ? ' · Detected · Read-only' : ''), file.unreadable ? undefined : rows.length);
          heading.firstChild.after(icon('file'));
          bar.append(heading);
          if (writable(file)) bar.append(addButton(file));
          if (!file.unreadable) bar.append(switchFor(`Include file ${file.path}`, file.included, () => gate(file), `use-${file.id}`));
          group.append(bar);
        }
        if (collapsed.has(file.id)) {
          if (file.unreadable) group.append(element('p', 'Can’t read file. Expand for details.', 'gold'));
        } else if (file.unreadable) {
          group.append(element('p', 'Can’t read this file. Check the path and access in Windows, then choose Refresh.', 'gold'));
        } else {
          if (!rows.length) group.append(element('p', 'No servers in this file. Choose + to add one.', 'mcp-note'));
          for (const server of rows) group.append(serverRow(file, server));
        }
      }
      if (query && !group.childElementCount) continue;
      found += count;
      head.append(disclosure(owner, owner, count));
      if (owner === 'User') head.append(button('Files', manageFiles, 'files', '', 'folder'), addButton());
      list.append(head);
      if (!collapsed.has(owner)) list.append(group);
    }
    if (!found && query) list.append(element('p', 'No matching servers. Clear the search to see all files.', 'mcp-note'));
    const all = files.flatMap(file => file.servers);
    totals.textContent = `${query ? `${found} of ` : ''}${all.length} listed servers · ${all.filter(s => s.enabled).length} on` +
      (files.some(file => file.unreadable) ? ' · 1 file unreadable' : '');
  }
  search.oninput = render;
  refresh.onclick = () => {
    for (const file of files) {
      for (const server of file.servers) {
        if (server.access === 'uncertain') server.access = 'required';
      }
    }
    const shared = files.find(file => file.unreadable);
    if (shared) {
      shared.unreadable = false;
      shared.servers.push(entry('shared-docs', 'Shared docs', 'https://public.example/shared', 'unknown', [], [], false));
    }
    render();
    totals.textContent += ' · Refreshed';
    if (shared) focus(shared.id);
  };
  function reveal(file, server) {
    search.value = filter = '';
    collapsed.delete(file.owner);
    collapsed.delete(file.id);
    expanded = server?.id;
  }

  function removeServer(file, server) {
    const signed = hasSavedSignIn(server);
    review('Remove this server?', pathOf(file, server),
      (signed ? 'Kora will sign you out of this server on this device first, then remove' : 'Remove') +
      ` this entry and its model permissions. The file and other entries stay in place. Pending reviews for this file end.${file.owner === 'User' ? ' Other apps using this file will also lose this entry.' : ''}`,
      'Remove server', () => {
        server.grants.clear();
        file.servers.splice(file.servers.indexOf(server), 1);
        reveal(file);
      }, file.id, { signOutFirst: signed ? server : null });
  }

  const environmentNames = ['LANG', 'LC_ALL', 'SystemRoot', 'WINDIR', 'DOTNET_ROOT', 'DOTNET_ROOT_X64'];
  function validDrivePath(value) {
    return /^[a-z]:\\/i.test(value) && value.slice(3).split('\\').every(part =>
      part && !/[ .]$/.test(part) && !/[/:*?"<>|%]/.test(part) && !reserved.test(part));
  }
  function programFields(program) {
    const section = element('div', '', 'mcp-program');
    const input = (value, placeholder) => {
      const control = element('input');
      control.value = value;
      control.placeholder = placeholder;
      control.autocomplete = 'off';
      control.spellcheck = false;
      return control;
    };
    function pathField(label, value, placeholder) {
      const field = element('label', label);
      const control = input(value ?? '', placeholder);
      field.append(control);
      section.append(field);
      return control;
    }
    function rows(environment, entries) {
      const group = element('div', '', 'mcp-fields');
      const heading = element('div', '', 'between');
      const add = button(environment ? 'Add variable' : 'Add argument', () => append(), '', '', 'plus');
      heading.append(element('span', environment ? 'Environment' : 'Arguments · one literal value per row'), add);
      section.append(heading, group);
      const fields = [];
      function update() {
        const selected = fields.map(field => field.key?.value);
        add.disabled = fields.length >= (environment ? environmentNames.length : 64);
        fields.forEach(({ key, value, remove }, index) => {
          const number = index + 1;
          if (key) {
            key.setAttribute('aria-label', `Variable ${number}`);
            for (const option of key.options) option.disabled = option.value !== key.value && selected.includes(option.value);
          }
          value.setAttribute('aria-label', environment ? `Value for ${key.value}` : `Argument ${number}`);
          remove.title = environment ? `Remove ${key.value}` : `Remove argument ${number}`;
          remove.setAttribute('aria-label', remove.title);
        });
      }
      function append(initial) {
        const row = element('div', '', 'mcp-value');
        const value = input(initial?.[1] ?? '', environment ? 'Value' : 'Literal argument');
        const key = environment ? select('Variable', environmentNames.map(name => [name, name]),
          initial?.[0] ?? environmentNames.find(name => fields.every(field => field.key.value !== name))) : null;
        if (key) {
          key.oninput = update;
          row.append(key);
        }
        const remove = button('', () => {
          const index = fields.findIndex(field => field.value === value);
          fields.splice(index, 1);
          row.remove();
          update();
          section.dispatchEvent(new Event('input', { bubbles: true }));
          (fields[index]?.value ?? add).focus();
        }, '', '', 'remove');
        fields.push({ key, value, remove });
        row.append(value, remove);
        group.append(row);
        update();
        if (!initial) {
          section.dispatchEvent(new Event('input', { bubbles: true }));
          (key ?? value).focus();
        }
      }
      for (const pair of entries) append(pair);
      return fields;
    }
    section.append(element('p', 'Sample values only. Use full paths on a fixed drive. No shell commands, installers or credentials.', 'mcp-note'));
    const command = pathField('Installed executable', program?.command, exampleProgram.command);
    const args = rows(false, Object.entries(program?.args ?? []));
    const cwd = pathField('Working folder', program?.cwd, exampleProgram.cwd);
    const env = rows(true, Object.entries(program?.env ?? {}));
    section.append(element('p', 'Only listed variables are passed. Kora provides private TEMP and TMP folders.', 'mcp-note'),
      element('p', launchWarning, 'gold'));
    function read() {
      return { command: command.value, args: args.map(field => field.value.value), cwd: cwd.value,
        env: Object.fromEntries(env.map(({ key, value }) => [key.value, value.value])) };
    }
    function validate() {
      let issue = '';
      const check = (control, message) => {
        const value = control.value;
        if (value.length > 2048 || /[\x00-\x1f\x7f-\x9f]/.test(value)) message = 'Use up to 2,048 characters per value without control characters.';
        if (/(password|client[_-]?secret|api[_-]?key|authorization|bearer|token|private key|github_pat_|gh[pousr]_|eyJ[\w-]{17,}\.)/i.test(value))
          message = 'Remove credentials. Use only non-sensitive sample values.';
        control.setAttribute('aria-invalid', String(!!message));
        if (message && !issue) issue = message;
      };
      check(command, (!validDrivePath(command.value) || !/\.exe$/i.test(command.value)) && 'Enter the full path to an installed .exe on a fixed drive.');
      let length = 0;
      for (const { value } of args) {
        length += value.value.length;
        check(value, length > 8192 && 'Use at most 8,192 characters across all arguments.');
      }
      check(cwd, !validDrivePath(cwd.value) && 'Enter a full working folder path without variables, relative steps or a trailing slash.');
      for (const { value } of env) check(value, !value.value.trim() && 'Enter a value for each environment variable or remove its row.');
      return issue;
    }
    return { section, read, validate };
  }

  function connectionSummary(name, connection) {
    if (typeof connection === 'string') return `${name} · HTTPS\n${connection}`;
    const { command, args, cwd, env } = connection;
    const variables = Object.entries(env).map(([key, value]) => `${key} = ${JSON.stringify(value)}`);
    return `${name} · Local program\nExecutable: ${command}\nArguments: ${args.map(arg => JSON.stringify(arg)).join(', ') || 'None'}\nWorking folder: ${cwd}\nEnvironment: ${variables.join('\n') || 'None'}`;
  }

  function editServer(file, server) {
    const fields = element('div');
    function field(title, control = element('input')) {
      const label = element('label', title);
      control.autocomplete = 'off';
      control.spellcheck = false;
      label.append(control);
      fields.append(label);
      return control;
    }
    const options = editableFiles().map(f => [f.id, `${f.path} (${f.servers.length})`]);
    const choose = !server && file?.owner !== 'Kora';
    const location = choose ? field('User file', select('User file', [
      ...options, ['new', 'Create a new file…']
    ], file?.id ?? options[0]?.[0] ?? 'new')) : null;
    if (!choose) fields.append(element('p', file.path, 'quiet'));
    const filename = field('New file in D:\\Work\\Engineering');
    filename.value = 'services.json';
    const name = field('Server name');
    name.value = server?.name ?? '';
    name.maxLength = 128;
    fields.className = 'mcp-editor';
    const title = element('span', 'Connection type');
    title.id = 'connection-label';
    const type = element('div', '', 'segments');
    type.setAttribute('role', 'radiogroup');
    type.setAttribute('aria-labelledby', title.id);
    for (const [value, text] of [['https', 'HTTPS'], ['stdio', 'Local program']]) {
      const choice = element('input');
      choice.type = 'radio';
      choice.name = 'connection';
      choice.value = value;
      choice.checked = value === (server?.program ? 'stdio' : 'https');
      const label = element('label', text);
      label.prepend(choice, icon('ok'));
      type.append(label);
    }
    fields.append(title, type);
    const url = field('Server address');
    url.value = server?.url || 'https://public.example/mcp';
    const https = element('div');
    https.append(url.parentElement, element('p', 'Use a sample .example address only. Sign in separately if needed. Don’t enter credentials.', 'mcp-note'));
    const local = programFields(server?.program);
    fields.append(https, local.section);
    const id = server?.id ?? `new-server-${next}`;
    function form() {
      const { actions, error } = modal(server ? 'Edit server' : 'Add MCP server', fields);
      const validate = () => {
        const creating = location?.value === 'new';
        const target = location ? files.find(f => f.id === location.value) : file;
        filename.parentElement.hidden = !creating;
        const path = creating ? `D:\\Work\\Engineering\\${filename.value}` : target.path;
        const invalidFile = creating && (!/^[a-z0-9_-]+\.json$/i.test(filename.value) || reserved.test(filename.value)
          || files.some(f => f.path.toLowerCase() === path.toLowerCase()));
        const duplicate = target?.servers.some(s => s !== server && s.name === name.value.trim());
        const invalidName = !name.value.trim() || duplicate;
        const program = type.querySelector(':checked').value === 'stdio';
        https.hidden = program;
        local.section.hidden = !program;
        const invalidUrl = !program && (url.value.length > 2048 || !/^https:\/\/[a-z0-9-]+\.example(?:\/[a-z0-9_./-]*)?$/.test(url.value));
        const programIssue = program ? local.validate() : '';
        const connection = program ? local.read() : url.value;
        const unchanged = server && name.value.trim() === server.name &&
          JSON.stringify(connection) === JSON.stringify(server.program ?? server.url);
        filename.setAttribute('aria-invalid', String(invalidFile));
        name.setAttribute('aria-invalid', String(invalidName));
        url.setAttribute('aria-invalid', String(invalidUrl));
        error.textContent = invalidFile ? 'Use a unique .json file name with letters, digits, hyphens or underscores.'
          : duplicate ? 'This file already has a server with that name. Choose another name or file.'
          : invalidName ? 'Enter a server name.' : invalidUrl ? 'Use an HTTPS .example address up to 2,048 characters without credentials, a query or a fragment.' : programIssue;
        reviewButton.disabled = !!error.textContent || unchanged;
        return { target, path, connection, program };
      };
      const reviewButton = button('Review changes', () => {
        const { target, path, connection, program } = validate();
        if (reviewButton.disabled) return;
        const change = connectionSummary(name.value.trim(), connection);
        const original = server ? `Before: ${connectionSummary(server.name, server.program ?? server.url)}\n\nAfter: ` : '';
        review(server ? 'Save changes to this server?' : 'Add this server?', `${path}\n${original}${change}`,
          `${target ? 'Keep all other entries.' : 'Create this file and add it to User files, switched off.'} The server starts off, without access or permissions.` +
          (server ? ' This removes the entry’s previous model permissions.' : '') +
          (server && hasSavedSignIn(server) ? ' This also clears only this server’s saved sign-in on this device, not your browser or provider sign-in.' : '') +
          (target ? ' Pending reviews for this file end.' : '') +
          (target?.owner !== 'Kora' ? ' Other apps that use the file will see the change.' : '') +
          (program ? `\n\n${launchWarning}` : ''),
          server ? 'Save changes' : target ? 'Add server' : 'Create file and add server', () => {
            const destination = target ?? { id: `file-${next}`, owner: 'User', path, included: false, servers: [] };
            if (!target) files.push(destination);
            const replacement = entry(id, name.value.trim(), connection, program ? 'program' : 'unknown', [], [], false);
            if (server) destination.servers.splice(destination.servers.indexOf(server), 1, replacement);
            else { destination.servers.push(replacement); next++; }
            reveal(destination, replacement);
          }, id, { back: form });
      }, '', 'primary');
      actions.append(cancel(), reviewButton);
      fields.oninput = validate;
      validate();
      if (!name.value) {
        error.textContent = '';
        name.removeAttribute('aria-invalid');
      }
      name.focus();
    }
    form();
  }

  function manageFiles() {
    const sources = element('div');
    const { actions } = modal('User files for MCP servers',
      element('p', 'These are sample paths. Removing a file from this list stops Kora using it. It does not delete the file or its servers.'), sources);
    const configured = files.filter(f => f.owner === 'User' && !f.detected);
    if (!configured.length) sources.append(element('p', 'Choose Add file to list an existing configuration.'));
    function choose(file) {
      const id = `file-${next}`;
      const path = collectionPath('servers', next++);
      const target = file ? `${file.path}\nReplace with: ${path}` : path;
      const names = file?.servers.map(s => s.name).join(', ');
      const consequence = file ? `Stop using ${names || 'the previous file'} in Kora. The original file is not deleted. ` : '';
      review(file ? 'Change this file location?' : 'Add this file to Kora?', target,
        `${consequence}The new file and its servers start off. This example uses a sample file.`, file ? 'Change file' : 'Add file', () => {
          const added = { id, path, owner: 'User', included: false,
            servers: [entry(`import-${next}`, 'Reports', 'https://public.example/reports', 'unknown', [], [], false)] };
          if (file) files.splice(files.indexOf(file), 1, added);
          else files.push(added);
          reveal(added);
        }, id, { back: manageFiles });
    }
    for (const file of configured) {
      const row = element('div', '', 'mcp-source');
      const path = element('span', file.path);
      if (file.unreadable) path.append(element('p', 'Can’t read file. Check access, then choose Refresh.', 'gold'));
      const signed = file.servers.filter(s => s.access === 'signed');
      const expired = file.servers.filter(s => s.access === 'expired');
      const uncertain = file.servers.some(s => s.access === 'uncertain');
      if (uncertain) path.append(element('p', 'Sign-out not confirmed. Close this list and choose Refresh to check the account.', 'gold'));
      if (signed.length) path.append(element('p', `Sign out of ${signed.map(s => s.name).join(', ')} before changing or removing this file.`, 'quiet'));
      if (expired.length) path.append(element('p', `Before changing this location, clear expired access for ${expired.map(s => s.name).join(', ')}. Choose Sign in, then Sign out.`, 'quiet'));
      row.append(path);
      if (!signed.length && !expired.length && !uncertain) {
        const change = button('', () => choose(file), '', '', 'pencil');
        const remove = button('', () => review('Remove file from the list?', file.path,
          `Kora will stop using ${file.unreadable ? 'all servers in this unreadable file' : file.servers.map(s => s.name).join(', ') || 'this file'}. The file and all entries stay on disk.`,
          'Remove from list', () => files.splice(files.indexOf(file), 1), 'files', { back: manageFiles }), '', '', 'remove');
        change.title = `Change ${file.path}`;
        remove.title = `Remove ${file.path} from list`;
        change.setAttribute('aria-label', change.title);
        remove.setAttribute('aria-label', remove.title);
        row.append(change, remove);
      }
      sources.append(row);
    }
    actions.append(button('Add file', () => choose()), button('Done', () => dialog.close(), '', 'primary'));
    actions.lastChild.focus();
  }

  function show(active, route) {
    search.hidden = simulation.hidden = refresh.hidden = !active;
    search.previousElementSibling.hidden = active;
    if (!active) return;
    const editingProgram = route === 'mcp-edit-program';
    const id = editingProgram ? 'program' : route.replace(/^mcp-/, '');
    for (const file of files) {
      const server = file.servers.find(s => s.id === id);
      if (server) reveal(file, server);
    }
    render();
    if (route === 'mcp-add') editServer();
    if (expanded === id) requestAnimationFrame(() => {
      const row = list.querySelector('.mcp-server [aria-expanded=true]');
      if (row && row.getBoundingClientRect().top > innerHeight / 2) row.scrollIntoView({ block: 'start' });
      if (editingProgram && row?.dataset.key === id && !search.hidden) list.querySelector('[data-key="edit-program"]')?.click();
    });
  }
  return { show, weeklyTools };
})();
