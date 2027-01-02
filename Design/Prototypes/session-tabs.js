// Offline only. Keep each chat's open documents and sample views mounted.
(() => {
  const chat = document.querySelector('.panel.chat');
  const actions = document.getElementById('chat-actions');
  const picker = document.getElementById('tab-picker');
  const attach = document.getElementById('attach-menu');
  const chip = chat.querySelector('[data-chat-permissions]');
  const releasePanel = document.getElementById('release-panel');
  const compact = () => !!document.querySelector('.compact-chat:target');
  const narrow = matchMedia('(max-width:800px)');
  const { icon, row, levels, outcomes, sample } = evidenceSamples;
  const chats = new Map();
  let current;

  function button(text, label = text) {
    const control = document.createElement('button');
    control.textContent = text;
    control.setAttribute('aria-label', label);
    return control;
  }

  const quick = document.createElement('div');
  quick.id = 'quick-review';
  quick.popover = 'auto';
  document.body.append(quick);
  chip.onclick = null;
  chip.popoverTargetElement = quick;
  chip.removeAttribute('aria-haspopup');
  quick.onbeforetoggle = event => {
    if (event.newState !== 'open') return;
    const more = button('Permissions for this chat');
    more.onclick = () => {
      quick.hidePopover();
      openTab('permissions');
    };
    quick.replaceChildren(more);
    chatPermissions.mount(quick, true);
  };

  function createChat({ id, name }) {
    let panel = id === 'project' ? chat.querySelector('.chat-document.project-only')
      : id === 'release' ? chat.querySelector('.release-document') : null;
    if (!panel) {
      panel = document.createElement('section');
      panel.className = 'chat-document';
      panel.setAttribute('aria-label', name);
      panel.innerHTML = '<div class="document-head"><nav class="doc-strip" aria-label="Session documents"></nav></div>';
      chat.append(panel);
    }
    const strip = panel.querySelector('.doc-strip');
    const add = button('', 'Open a tab for this chat');
    add.title = 'Open a tab for this chat';
    add.className = 'tool add-tab';
    add.append(icon('plus'));
    add.popoverTargetElement = picker;
    strip.after(add);
    const back = button('Back to conversation');
    back.onclick = hide;
    const footer = document.createElement('footer');
    footer.className = 'session-footer between';
    const files = [...panel.querySelectorAll('.file-choice')];
    const preview = files[0];
    const openPreview = button('Open in own tab');
    openPreview.className = 'open-preview';
    openPreview.onclick = () => {
      const key = state.preview.hash || 'release';
      openFile(key);
      if (key !== 'release') location.hash = key;
      else if (compact()) location.hash = 'chat';
      state.tabs.get(key).open.focus();
    };
    footer.append(openPreview, back);
    panel.append(footer);
    const state = { id, name, panel, strip, files, preview, tabs: new Map(), order: [], hidden: false };
    for (const file of files) {
      const row = document.createElement('div');
      row.className = 'file-entry';
      const label = file.innerText.trim() || file.textContent.trim();
      const more = contextMenu.button(`File actions for ${label}`);
      file.replaceWith(row);
      row.append(file, more);
      contextMenu.bind(row, label, () => {
        const message = chat.querySelector(file.hash ? `.artifact-link[href="${file.hash}"]` : '.artifact-link[for=release-panel]');
        const items = [{ label: 'Open', run: () => file.click() }];
        if (message) items.push({ label: 'Go to message', run: () => {
          hide();
          const target = message.closest('.reply,.user');
          if (compact()) target.classList.add('reveal-origin');
          target.focus();
          target.scrollIntoView({ block: 'center' });
        } });
        if (file.hash === '#sent-file') {
          items.push({ label: 'Ask about this file…', run: () => contextMenu.review('Ask about Meeting notes.txt',
            'Project notes · Review the saved text and question before sharing them once with the on-device model.', 'Question about this copy') },
          null, { label: 'Remove copy…', danger: true, run: () => contextMenu.review('Remove Meeting notes.txt from Project notes?',
            'This removes only the saved copy. It does not delete the original file or retract text already shared.') });
        }
        return items;
      }, more, file);
      file.onclick = event => {
        if (state.order.at(-1) === 'attachments') {
          event.preventDefault();
          state.preview = file;
          present();
        } else openFile(file.hash || 'release');
      };
    }
    for (const file of strip.querySelectorAll('.file-title')) {
      const key = file.hash || 'release';
      state.tabs.set(key, makeTab(state, key, file));
      file.onclick = () => openFile(key);
    }
    return state;
  }

  function makeTab(owner, key, open, page) {
    const tab = document.createElement('span');
    tab.className = page ? 'session-tab' : 'session-tab file-tab';
    const close = button('', `Close ${open.textContent.trim()}`);
    close.title = close.getAttribute('aria-label');
    close.append(icon('x'));
    function closeTabs(targets) {
      if (current !== owner || targets.some(node => node.parentElement !== owner.strip)) return;
      const active = owner.order.at(-1);
      for (const node of targets) node.remove();
      owner.order = owner.order.filter(id => owner.tabs.get(id).tab.isConnected);
      const next = owner.tabs.get(owner.order.findLast(id => !compact() || owner.tabs.get(id).page));
      if (!next) { hide(); return; }
      if (!owner.order.includes(active)) next.open.click();
      next.open.focus();
    }
    close.onclick = () => closeTabs([tab]);
    tab.append(open, close);
    const file = owner.files.find(item => (item.hash || 'release') === key);
    contextMenu.tab(tab, open.textContent.trim(), closeTabs, file && (() => {
      if (owner.panel.classList.contains('showing-session')) openTab('attachments');
      owner.panel.querySelector('.file-toggle input').checked = true;
      file.closest('details').open = true;
      file.focus();
      file.scrollIntoView({ block: 'nearest' });
    }));
    return { tab, open, page };
  }

  function activate(key) {
    const { tabs, strip, order } = current;
    const { tab } = tabs.get(key);
    if (!tab.isConnected) strip.append(tab);
    current.order = [...order.filter(item => item !== key), key];
    current.hidden = false;
    present();
  }

  function openFile(key) {
    if (!current.tabs.has(key)) return;
    if (!current.openedFiles && current.id === 'project' && !current.order.length) {
      current.openedFiles = true;
      const second = key === '#decision' ? '#comparison' : key;
      for (const file of ['#decision', second]) {
        current.strip.append(current.tabs.get(file).tab);
        if (file !== key) current.order.push(file);
      }
    }
    current.openedFiles = true;
    activate(key);
  }

  function present() {
    const sheet = document.querySelector('.tab-filters:popover-open');
    if (sheet) sheet.hidePopover();
    const { panel, tabs, order, id, hidden, files, preview } = current;
    const selected = order.at(-1);
    const session = !!tabs.get(selected)?.page;
    const visible = !hidden && !!selected && (!compact() || session);
    if (id === 'release') releasePanel.checked = !!visible;
    for (const state of chats.values()) {
      state.panel.classList.toggle('open-panel', !!visible && state === current);
    }
    const browsing = selected === 'attachments' && !!preview;
    panel.classList.toggle('showing-session', session && !browsing);
    panel.classList.toggle('showing-attachments', browsing);
    const fileKey = browsing ? preview.hash : selected;
    for (const file of files) {
      if (file.hash === fileKey || id === 'release') {
        file.setAttribute('aria-current', 'true');
        file.closest('details').open = true;
      } else file.removeAttribute('aria-current');
    }
    for (const article of panel.querySelectorAll('.artifact-view')) {
      article.classList.toggle('current-artifact', !!fileKey && article.classList.contains(fileKey.slice(1)));
    }
    for (const [type, tab] of tabs) {
      if (tab.page?.classList.contains('session-page')) tab.page.hidden = selected !== type;
      tab.open.setAttribute(tab.open.hash ? 'aria-current' : 'aria-pressed', selected === type);
    }
    chat.querySelector('.chatmain').inert = !!visible && compact();
    if (visible) tabs.get(selected).tab.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }

  function hide() {
    current.hidden = true;
    present();
    const trigger = chat.querySelector('.session-trigger');
    (trigger.getClientRects().length ? trigger : chat.querySelector('.switch-title')).focus();
  }

  function selectChat() {
    contextMenu.dismiss();
    const choice = chatPermissions.current();
    if (!chats.has(choice.id)) chats.set(choice.id, createChat(choice));
    current = chats.get(choice.id);
    for (const menu of [actions, picker, quick, attach, document.getElementById('session-list')]) {
      if (menu.matches(':popover-open')) menu.hidePopover();
    }
    present();
  }
  document.addEventListener('chat-selected', selectChat);
  selectChat();
  window.addEventListener('hashchange', event => {
    if (new URL(event.oldURL).hash.startsWith('#compact-') || new URL(event.oldURL).hash === '#later') {
      if (current.tabs.get(current.order.at(-1))?.page && !current.hidden && !compact()) return;
    }
    if (document.querySelector('.reading:target') && current.id === 'project') openFile(location.hash);
    if (location.hash === '#chat' && current.id === 'project') hide();
  });
  document.querySelector('.hide-documents').onclick = event => {
    event.preventDefault();
    hide();
  };
  document.querySelector('.show-documents').onclick = event => {
    event.preventDefault();
    if (!current.order.length || compact() && !current.tabs.get(current.order.at(-1)).page) {
      openTab('attachments');
      return;
    }
    current.hidden = false;
    present();
  };
  chat.querySelector('.project-only .return-chat').onclick = event => {
    event.preventDefault();
    hide();
  };
  releasePanel.addEventListener('change', event => {
    if (releasePanel.checked && (!current.order.length || compact() && !current.tabs.get(current.order.at(-1)).page)) {
      event.stopImmediatePropagation();
      openTab('attachments');
      return;
    }
    if (current.tabs.get(current.order.at(-1))?.page) {
      // A session tab uses the same caption toggle, without opening a file or expanding.
      event.stopImmediatePropagation();
      current.hidden = !releasePanel.checked;
      present();
    } else if (releasePanel.checked) openFile('release');
    else hide();
  }, { capture: true });
  chat.querySelector('.artifact-link[for=release-panel]').onclick = event => {
    event.preventDefault();
    openFile('release');
    if (compact()) location.hash = 'chat';
  };
  for (const link of document.querySelectorAll('.chat a.artifact-link,.artifact-examples a')) {
    link.addEventListener('click', () => openFile(link.hash));
  }
  attach.querySelector('[data-type]').onclick = () => {
    attach.hidePopover();
    openTab('attachments');
  };

  for (const menu of [picker, actions, quick, attach]) {
    menu.addEventListener('beforetoggle', event => {
      if (event.newState !== 'open') return;
      const opener = event.source ?? document.activeElement;
      menu.onkeydown = key => {
        if (key.key !== 'Escape') return;
        key.preventDefault();
        menu.hidePopover();
        opener.focus();
      };
    });
  }
  picker.ontoggle = event => {
    if (event.newState === 'open') picker.firstElementChild.focus();
  };
  picker.addEventListener('keydown', event => {
    if (!['ArrowUp', 'ArrowDown'].includes(event.key)) return;
    event.preventDefault();
    const choices = [...picker.children];
    const next = choices.indexOf(document.activeElement) + (event.key === 'ArrowDown' ? 1 : -1);
    choices[(next + choices.length) % choices.length].focus();
  });
  for (const choice of picker.children) {
    choice.onclick = () => {
      picker.hidePopover();
      if (actions.matches(':popover-open')) actions.hidePopover();
      openTab(choice.dataset.type);
    };
  }
  document.addEventListener('keydown', event => {
    if (event.key !== 'Escape' || event.defaultPrevented || document.querySelector(':popover-open,dialog[open]')) return;
    if ((compact() || narrow.matches) && current.panel.classList.contains('open-panel')
        && document.querySelector('.chat-state:target')) hide();
  });

  function openTab(type) {
    const { tabs, panel, name } = current;
    const choice = picker.querySelector(`[data-type="${type}"]`);
    if (!tabs.has(type)) {
      const title = choice.textContent;
      const open = button(title);
      open.prepend(choice.firstElementChild.cloneNode(true));
      open.onclick = () => openTab(type);
      const browser = type === 'attachments' && panel.querySelector('.artifact-body');
      const page = browser || document.createElement('section');
      page.id = `${current.id}-${type}`;
      open.setAttribute('aria-controls', page.id);
      if (!browser) {
        page.className = 'session-page';
        const heading = document.createElement('h2');
        heading.textContent = `${title} · ${name}`;
        page.append(heading);
        panel.querySelector('.session-footer').before(page);
        if (type === 'attachments') page.append('No files or pages in this chat. Use the paperclip to attach a file.');
        else if (type === 'permissions') chatPermissions.mount(page);
        else records(page, type, current);
      }
      tabs.set(type, makeTab(current, type, open, page));
    }
    const { open, page } = tabs.get(type);
    if (type === 'attachments' && current.files.length) panel.querySelector('.file-toggle input').checked = true;
    activate(type);
    open.focus();
    return page;
  }

  function sessionFilters(sheet, type, name, kinds, defaults, state, render) {
    const trigger = sheet.parentElement.querySelector('.record-search button:last-child');
    const id = sheet.closest('.session-page').id;
    sheet.innerHTML = `
      <div class="between"><h2></h2><button>Reset filters</button><button class="tool" aria-label="Close filters"></button></div>
      <p class="meta"><b></b> · <span>Read samples to see matches</span></p>
      <h3>When</h3><div class="criteria" role="radiogroup" aria-label="When"></div>
      <div class="custom-dates" hidden>
        <label>From <input type="datetime-local" max="9999-12-31T23:59" aria-label="From, local time"></label>
        <label>To <input type="datetime-local" max="9999-12-31T23:59" aria-label="To, local time"></label>
        <p role="status"></p>
      </div>
      <h3></h3><div class="criteria" role="radiogroup"></div><p class="meta"></p>`;
    sheet.querySelector('h2').textContent = `Filter ${type}`;
    sheet.querySelector('b').textContent = name;
    const [when, kind] = sheet.querySelectorAll('.criteria');
    when.id = `${id}-when`;
    kind.id = `${id}-kind`;
    const title = type === 'logs' ? 'Minimum level' : type === 'audit' ? 'Result' : 'Activity type';
    kind.previousElementSibling.textContent = title;
    kind.setAttribute('aria-label', title);
    kind.nextElementSibling.textContent = type === 'logs' ? 'Includes this level and higher levels.'
      : type === 'audit' ? 'Matches the recorded result only.' : 'Matches the recorded activity type only.';
    const dates = sheet.querySelector('.custom-dates');
    const [from, to] = dates.querySelectorAll('input');
    const issue = dates.querySelector('p');
    issue.id = `${id}-period-help`;
    for (const field of [from, to]) field.setAttribute('aria-describedby', issue.id);
    function validate() {
      issue.textContent = evidenceSamples.periodIssue(from, to);
      for (const field of [from, to]) field.setAttribute('aria-invalid', !!issue.textContent);
      if (!issue.textContent) {
        Object.assign(state, { when: 'Custom', from: from.value, to: to.value });
        render();
      }
    }
    from.oninput = to.oninput = validate;
    evidenceSamples.populate(when, 'when', Object.keys(evidenceSamples.periods), value => {
      dates.hidden = value !== 'Custom';
      if (!dates.hidden) return validate();
      state.when = value;
      render();
    });
    evidenceSamples.populate(kind, 'kind', kinds, value => {
      state.kind = value;
      render();
    });
    function sync() {
      for (const input of when.querySelectorAll('input')) input.checked = input.value === state.when;
      for (const input of kind.querySelectorAll('input')) input.checked = input.value === state.kind;
      dates.hidden = state.when !== 'Custom';
      from.value = state.from ?? '';
      to.value = state.to ?? '';
      issue.textContent = '';
      for (const field of [from, to]) field.removeAttribute('aria-invalid');
    }
    function reset(fields = Object.keys(defaults)) {
      for (const field of fields) state[field] = defaults[field];
      if (fields.includes('when')) {
        delete state.from;
        delete state.to;
      }
      sync();
      render();
    }
    const [resetButton, close] = sheet.querySelectorAll('button');
    resetButton.onclick = () => {
      reset();
      when.querySelector(':checked').focus();
    };
    close.append(icon('x'));
    close.onclick = () => {
      sheet.hidePopover();
      trigger.focus();
    };
    sheet.onbeforetoggle = event => {
      if (event.newState === 'open') sync();
    };
    sheet.ontoggle = event => {
      if (event.newState === 'open') {
        sheet.scrollTop = 0;
        when.querySelector(':checked').focus({ preventScroll: true });
      }
    };
    sheet.onkeydown = event => {
      if (event.key !== 'Escape') return;
      event.preventDefault();
      close.click();
    };
    return { reset, count: sheet.querySelector('.meta span') };
  }

  function records(page, type, owner) {
    const audit = type === 'audit';
    const activity = type === 'activity';
    const kinds = activity ? ['Any activity', 'Request', 'Answer', 'Question', 'Permission'] : audit ? outcomes : levels;
    const defaults = { kind: type === 'logs' ? 'Information' : kinds[0], when: type === 'logs' ? 'Last hour' : 'Last 24 hours' };
    const state = { ...defaults };
    const toolbar = document.createElement('div');
    toolbar.className = 'record-tools';
    const field = document.createElement('div');
    field.className = 'record-search';
    const search = document.createElement('input');
    search.type = 'search';
    search.maxLength = 256;
    search.autocomplete = 'off';
    search.placeholder = audit ? 'Search recorded actions' : activity ? 'Find in activity' : 'Search messages or saved values';
    search.setAttribute('aria-label', `Search ${type} in ${owner.name}`);
    const clear = button('', 'Clear search text');
    clear.className = 'tool';
    clear.append(icon('x'));
    const trigger = button('', `Filter ${type}`);
    trigger.title = `Filter ${type}`;
    const badge = document.createElement('span');
    badge.className = 'badge';
    trigger.append(icon('filter'), badge);
    field.append(icon('search'), search, clear, trigger);
    const sheet = document.createElement('div');
    sheet.className = 'filters filter-sheet tab-filters';
    sheet.setAttribute('role', 'region');
    sheet.setAttribute('aria-label', `Filter ${type}`);
    sheet.popover = 'auto';
    trigger.popoverTargetElement = sheet;
    const chips = document.createElement('div');
    chips.className = 'applied-filters';
    const read = button(`Read ${type}`);
    read.prepend(icon('reload'));
    const status = document.createElement('p');
    status.className = 'meta';
    status.setAttribute('role', 'status');
    const list = document.createElement('ul');
    toolbar.append(field, read, sheet);
    const results = document.createElement('div');
    results.append(toolbar, status, chips, list);
    page.append(results);
    const subject = owner.id === 'project' ? 'sidebar decision' : 'release checklist';
    const answered = ['project', 'release'].includes(owner.id);
    const entry = (age, kind, message, text) => ({
      ...sample(age, owner.id, kind, message, text), chatName: owner.name
    });
    const request = entry(1, 'Succeeded', `Kora saved the ${subject} answer.`, 'conversation.answer.save');
    let loaded, timer;
    const filters = sessionFilters(sheet, type, owner.name, kinds, defaults, state, render);
    function auditItem() {
      const item = row(request);
      const logs = button('View logs for this operation');
      logs.onclick = () => openTab('logs').showLinked('Saved answer', type);
      item.querySelector('.meta').after(logs);
      return item;
    }
    function render() {
      clearTimeout(timer);
      const description = activity ? 'Requests, questions and answers' : audit ? 'Recorded decisions and outcomes' : 'Diagnostic messages';
      const { start, end, criteria } = evidenceSamples.filterRange(state, type);
      const changed = Object.keys(defaults).filter(key => state[key] !== defaults[key]);
      badge.hidden = !changed.length;
      badge.textContent = changed.length;
      trigger.setAttribute('aria-label', `Filter ${type}, ${changed.length} non-default filter${changed.length === 1 ? '' : 's'}`);
      chips.hidden = !changed.length;
      chips.replaceChildren();
      for (const key of changed) {
        const remove = button('', `Remove ${criteria[key]} filter`);
        if (key === 'kind') remove.append(evidenceSamples.mark(state.kind), criteria.kind.slice(state.kind.length));
        else remove.append(criteria[key]);
        remove.append(icon('x'));
        remove.onclick = () => {
          filters.reset([key]);
          (chips.hidden ? trigger : chips.firstElementChild).focus();
        };
        chips.append(remove);
      }
      const reset = button('Reset filters');
      reset.onclick = () => {
        filters.reset();
        trigger.focus();
      };
      chips.append(reset);
      const summary = `${criteria.when} · ${criteria.kind}`;
      if (!loaded) {
        status.textContent = `${summary} · ${description}. Choose Read ${type} to see samples for this chat.`;
        return;
      }
      const matches = loaded.filter(record => record.time >= start && record.time <= end && (type === 'logs'
        ? kinds.indexOf(record.kind) >= kinds.indexOf(state.kind) : state.kind === kinds[0] || record.kind === state.kind)
        && record.text.toLowerCase().includes(search.value.trim().toLowerCase()));
      const count = `${matches.length} of ${loaded.length} samples`;
      filters.count.textContent = count;
      status.textContent = `${summary} · ${matches.length ? count : !loaded.length ? 'There are no sample records for this chat.'
        : search.value ? 'No matches. Clear the search or change the filters.' : 'No matches. Change the time or filters.'}`;
      list.replaceChildren(...matches.map(record => record === request ? auditItem() : row(record)));
    }
    read.onclick = () => {
      if (owner !== current) return;
      if (activity) {
        const state = document.querySelector(`#compact-sessions [data-chat="${owner.id}"]`).dataset.state;
        loaded = answered ? [entry(1, 'Answer', `Kora prepared the ${subject}.`), entry(2, 'Request', `You asked for the ${subject}.`)]
          : [entry(3, 'Request', 'You sent a message.')];
        if (state === 'permission') loaded.unshift(entry(1, 'Permission', 'Kora asked to read the list.'));
        if (state === 'answer') loaded.unshift(entry(1, 'Question', 'Kora asked which screen to review first.'));
      } else {
        loaded = evidenceSamples.read(type, owner.id);
        if (answered && audit) loaded.unshift(request);
      }
      read.replaceChildren(icon('reload'), 'Refresh');
      read.setAttribute('aria-label', `Refresh ${type}`);
      render();
    };
    search.oninput = () => {
      clearTimeout(timer);
      timer = setTimeout(render, 300);
    };
    clear.onclick = () => {
      search.value = '';
      render();
      search.focus();
    };
    search.onkeydown = event => {
      if (event.key === 'Escape' && search.value) {
        event.preventDefault();
        clear.click();
      }
    };
    render();

    const linked = document.createElement('div');
    linked.className = 'linked-records';
    linked.hidden = true;
    page.append(linked);
    page.showLinked = (label, origin) => {
      const back = button(origin ? 'Back to audit' : 'Back to chat audit');
      const note = document.createElement('p');
      note.textContent = `${label} · Only this ${origin ? 'operation' : 'message'}`;
      const result = document.createElement('ul');
      result.append(origin ? row(entry(1, 'Information', `The ${subject} answer was written to local storage.`)) : auditItem());
      linked.replaceChildren(back, note, result);
      linked.hidden = false;
      results.hidden = true;
      back.onclick = () => {
        linked.hidden = true;
        results.hidden = false;
        if (origin) openTab(origin);
        else search.focus();
      };
      back.focus();
    };
  }

  for (const link of chat.querySelectorAll('.message-audit')) {
    link.onclick = () => openTab('audit').showLinked(link.dataset.message);
  }
  for (const message of chat.querySelectorAll('.message-list .reply,.message-list .user')) {
    if (message.closest('.knowledge-example')) continue;
    const answer = message.classList.contains('reply');
    const prompt = answer && message.previousElementSibling.previousElementSibling;
    const audit = message.querySelector('.message-audit');
    const more = contextMenu.button(answer ? 'Answer actions' : 'Message actions');
    function excerpt(node) {
      const text = (node.querySelector('p') ?? node).cloneNode(true);
      text.querySelectorAll('.artifacts,.meta,.context-trigger').forEach(child => child.remove());
      return text.textContent.trim();
    }
    if (audit) audit.before(more);
    else message.append(more);
    message.tabIndex = 0;
    contextMenu.bind(message, more.getAttribute('aria-label'), () => {
      const source = `${current.name} · ${excerpt(message)}`;
      const items = [{ label: 'Reply', run: () => contextMenu.review('Reply to this message', source, 'Reply') }];
      if (answer) items.push(
        { label: 'What Kora used', run: () => contextMenu.review('What Kora used',
          `${current.name} · On-device model\n${excerpt(prompt)}`) },
        { label: 'Export…', run: () => contextMenu.review('Review answer before export', `${source}\nChoose a destination and review access before saving outside Kora.`) }
      );
      if (audit) items.push(null, { label: audit.textContent, run: () => audit.click() });
      return items;
    }, more);
  }
  for (const link of chat.querySelectorAll('#session-list [data-session]')) {
    const choice = document.querySelector(`#compact-sessions [data-chat="${link.dataset.session}"]`);
    const name = choice?.querySelector('.chat-name').textContent ?? link.textContent;
    const row = document.createElement('div');
    row.className = link.className;
    link.className = 'session-target';
    link.replaceWith(row);
    const more = contextMenu.button(`Conversation actions for ${name}`);
    row.append(link, more);
    link.tabIndex = 0;
    if (link.matches('label')) link.onkeydown = event => {
      if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); link.click(); }
    };
    contextMenu.bind(row, name, () => contextMenu.session(name, {
      done: !choice,
      working: choice?.dataset.state === 'working',
      permissions: () => {
        if (choice.dataset.chat !== current.id) choice.click();
        openTab('permissions');
      }
    }), more, link);
  }
  document.addEventListener('open-chat-permissions', () => openTab('permissions'));
  window.addEventListener('pageshow', () => {
    const query = new URLSearchParams(location.search);
    if (!document.querySelector('.chat-state:target')) return;
    if (document.querySelector('.reading:target')) openFile(location.hash);
    if (compact() && query.get('sample') === 'review') document.querySelector('#compact-sessions [data-chat=review]').click();
    const type = query.get('permissions') === 'chat' ? 'permissions' : query.get('tab');
    if ([...picker.children].some(choice => choice.dataset.type === type)) {
      const page = openTab(type);
      if (query.get('filters') === type) page.querySelector('.record-search button:last-child')?.click();
    }
  }, { once: true });
})();
