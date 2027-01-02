// One offline example per chat. The composer and its draft stay mounted.
const chatPermissions = (() => {
  const chip = document.querySelector('[data-chat-permissions] span').parentElement;
  const switcher = document.getElementById('compact-sessions');
  const workbench = document.getElementById('permissions-heading');
  const composerStudy = document.querySelector('.permission-action');
  const modes = new Map();
  const temporary = new Map([
    ['project', [['Read this page', 'https://handbook.example.org/notes.html'], ['Read this file', 'D:\\Work\\Outline.md']]],
    ['release', [['Run this program', 'C:\\Tools\\Review.exe · Only with “--version”']]],
    ['workshop', [['Read this page', 'https://workshop.example.org/agenda.html']]],
    ['notes', [['Read this file', 'D:\\Work\\Outline.md']]]
  ]);
  const dialog = document.createElement('dialog');
  dialog.className = 'chat-permissions';
  dialog.setAttribute('aria-labelledby', 'chat-access-title chat-access-name');
  dialog.innerHTML = `
    <header><div><h2 id="chat-access-title">Permissions for this chat</h2><span id="chat-access-name"></span></div></header>
    <section>
      <fieldset>
        <legend>Review mode</legend>
        <label><input type="radio" name="review" value="Review all"><span>Review all<small>Ask before actions you haven’t already allowed.</small></span></label>
        <label><input type="radio" name="review" value="Model review"><span>Model review<small>A separate AI checks actions and asks if unsure.</small></span></label>
        <label><input type="radio" name="review" value="Approve all"><span>Approve all<small>Allow eligible actions and data sharing without asking.</small></span></label>
      </fieldset>
      <p>Sign-in, privacy and safety checks still apply.</p>
      <h3>Allowed only in this chat</h3>
      <p>These permissions end when you mark this chat done or delete it. Closing the window doesn’t end them.</p>
      <div id="temporary-rules" aria-live="polite"></div>
    </section>
    <footer><a>Permissions for all chats</a><button>Close</button></footer>`;
  document.body.append(dialog);
  const close = dialog.querySelector('footer button');
  const all = dialog.querySelector('a');
  all.href = workbench ? '#permissions' : 'workbench.html#permissions';
  all.onclick = () => dialog.close();
  close.onclick = () => dialog.close();
  dialog.onkeydown = event => {
    if (event.key === 'Escape') {
      event.preventDefault();
      dialog.close();
    }
  };
  dialog.onclose = () => {
    if (composerStudy && location.hash === '#permissions') history.replaceState(null, '', '#compose');
  };

  function current() {
    const row = switcher?.querySelector('[aria-current]') ?? switcher?.firstElementChild;
    if (location.hash === '#new' && document.getElementById('new')) return { id: 'new', name: 'New conversation' };
    const id = row?.dataset.chat ?? chip.dataset.chatPermissions;
    const name = id === 'workshop' && ['#renamed', '#voice-rename'].includes(location.hash) ? 'Workshop agenda'
      : row?.querySelector('.chat-name').textContent ?? (id === 'project' ? 'Project notes' : 'Design workshop');
    return { id, name };
  }

  function sync() {
    const { id } = current();
    if (document.querySelector('.done-state:target')) temporary.delete('workshop');
    chip.querySelector('span').textContent = modes.get(id) ?? 'Review all';
    for (const radio of document.querySelectorAll('.chat-permissions[data-chat] input[type=radio]')) {
      radio.checked = radio.value === (modes.get(radio.closest('[data-chat]').dataset.chat) ?? 'Review all');
    }
    if (dialog.open && dialog.dataset.chat !== id) dialog.close();
  }

  function bind(container, id) {
    container.dataset.chat = id;
    for (const radio of container.querySelectorAll('input')) {
      radio.name = `review-${id}-${container.id}`;
      radio.checked = radio.value === (modes.get(id) ?? 'Review all');
      radio.onchange = () => {
        modes.set(id, radio.value);
        sync();
      };
    }
    const list = container.querySelector('.temporary-rules, #temporary-rules');
    if (!list) return;
    const entries = temporary.get(id) ?? [];
    function render() {
      list.replaceChildren();
      if (!entries.length) list.textContent = 'No permissions saved just for this chat.';
      for (const entry of entries) {
        const [action, target, source] = entry;
        const row = document.createElement('div');
        row.className = 'grant';
        const description = document.createElement('span');
        const detail = document.createElement('small');
        detail.textContent = target;
        description.append(action, detail);
        if (source) {
          const code = document.createElement('pre');
          code.textContent = source;
          description.append(code);
        }
        const remove = document.createElement('button');
        remove.textContent = 'Remove';
        remove.setAttribute('aria-label', `Remove: ${action} · ${target}`);
        remove.onclick = () => {
          entries.splice(entries.indexOf(entry), 1);
          render();
          (list.querySelector('button') ?? container.querySelector('a')).focus();
        };
        row.append(description, remove);
        list.append(row);
      }
    }
    render();
  }

  function show() {
    const { id, name } = current();
    dialog.querySelector('#chat-access-name').textContent = name;
    bind(dialog, id);
    dialog.showModal();
  }

  for (const button of document.querySelectorAll('[data-chat-permissions]')) {
    button.title = 'Permissions for this chat';
    button.setAttribute('aria-haspopup', 'dialog');
    button.onclick = show;
  }
  document.addEventListener('chat-selected', sync);
  window.addEventListener('hashchange', () => {
    if (dialog.open) dialog.close();
    sync();
    if (composerStudy && location.hash === '#permissions') show();
  });
  sync();
  const example = new URLSearchParams(location.search).get('permissions');
  if (composerStudy && location.hash === '#permissions' ||
      !workbench && switcher && example === 'chat' && ['#chat', '#compact', '#later'].includes(location.hash)) {
    chip.focus();
    document.dispatchEvent(new Event('open-chat-permissions'));
  }
  if (workbench && example === 'script' && location.hash === '#chat') {
    const report = document.getElementById('report-review');
    const owner = current().id;
    report.querySelector('header span').textContent = `${current().name} · On-device model`;
    for (const button of report.querySelectorAll('button')) {
      button.onclick = () => report.close(button.value);
    }
    report.addEventListener('close', () => {
      if (report.returnValue !== 'chat' || owner !== current().id) return;
      const entries = temporary.get(owner) ?? [];
      entries.push(['Run “Count reports”', 'This exact script can read Reports. The model gets no direct access.', report.querySelector('pre').textContent]);
      temporary.set(owner, entries);
      show();
    });
    report.showModal();
  }
  return { current, mount(container, quick = false) {
    const { id } = current();
    container.classList.add('chat-permissions');
    const content = dialog.querySelector('section').cloneNode(true);
    const modes = document.createElement('div');
    modes.className = 'segments';
    modes.setAttribute('role', 'radiogroup');
    modes.setAttribute('aria-label', 'Review mode');
    for (const label of content.querySelectorAll('fieldset label')) {
      label.querySelector('input').after(evidenceSamples.icon('ok'));
      modes.append(label);
    }
    content.querySelector('fieldset').append(modes);
    if (quick) {
      container.prepend(content.querySelector('fieldset'), content.querySelector('p'));
    } else {
      const list = content.querySelector('#temporary-rules');
      list.removeAttribute('id');
      list.className = 'temporary-rules';
      content.append(all.cloneNode(true));
      container.append(content);
    }
    bind(container, id);
  } };
})();
