let openerButton;
for (const menu of document.querySelectorAll('.title-options')) {
  menu.addEventListener('beforetoggle', event => {
    if (event.newState === 'open') openerButton = event.source ?? document.activeElement;
  });
}
document.addEventListener('keydown', event => {
  if (event.key !== 'Escape') return;
  const menu = document.querySelector('.title-options:popover-open');
  if (!menu) return;
  event.preventDefault();
  menu.hidePopover();
  openerButton.focus();
});

const types = document.getElementById('component-types');
if (types) {
  const theme = document.querySelector('.theme');
  if (new URLSearchParams(location.search).get('theme') === 'light') theme.open = true;
  function matchTheme() {
    for (const link of document.querySelectorAll('a[href$="#sources"],a[href*="documents.html"],a[href*="workbench.html"][href$="#permissions"]')) {
      if (link.pathname !== location.pathname) link.search = theme.open ? '?theme=light' : '';
    }
  }
  matchTheme();
  theme.addEventListener('toggle', matchTheme);
  types.addEventListener('beforetoggle', event => {
    if (event.newState !== 'open') return;
    const current = [...types.children].find(link => types.dataset.current ? link.hash === types.dataset.current : link.href === location.href);
    types.querySelector('[aria-current]')?.removeAttribute('aria-current');
    (current ?? types.querySelector('[data-default]')).setAttribute('aria-current', 'true');
  });
  types.addEventListener('click', event => {
    const link = event.target.closest('a');
    if (!link) return;
    if (link.hasAttribute('aria-current') && !document.querySelector('.documents:not([hidden])')) event.preventDefault();
    types.hidePopover();
  });
}

const sessions = document.getElementById('compact-sessions');
if (sessions) {
  const title = document.querySelector('.compact-switch button');
  const badge = title.querySelector('.attention-badge');
  const release = document.getElementById('release-chat');
  const releasePanel = document.getElementById('release-panel');
  const workshop = sessions.querySelector('[data-chat="workshop"]');
  const rows = [...sessions.children];

  function selectChat(row) {
    sessions.querySelector('[aria-current]')?.removeAttribute('aria-current');
    row.setAttribute('aria-current', 'true');
    title.querySelector('.chat-name').textContent = row.querySelector('.chat-name').textContent;
    if (release) release.checked = row.dataset.chat === 'release';

    // Keep the original document, composer and question controls mounted.
    document.body.classList.toggle('visiting', row.hasAttribute('data-preview'));
    for (const sample of document.querySelectorAll('[data-for-chat]')) {
      sample.hidden = sample.dataset.forChat !== row.dataset.chat;
    }
    const count = rows.filter(other => other !== row && ['answer', 'permission'].includes(other.dataset.state)).length;
    badge.hidden = !count;
    badge.textContent = count;
    const reason = `${count} other ${count === 1 ? 'chat needs' : 'chats need'} an answer or permission`;
    badge.setAttribute('aria-label', reason);
    title.title = count ? `Switch conversation · ${reason}` : 'Switch conversation';
    document.dispatchEvent(new Event('chat-selected'));
  }

  function syncExample() {
    if (workshop) {
      workshop.dataset.state = document.querySelector('.question-state:target') ? 'answer'
        : document.querySelector('.sent-state:target,.retry-state:target,.work-state:target,.queue-state:target') ? 'working' : 'idle';
    }
    const reading = ['#reading-list', '#compact-reading-list'].includes(location.hash);
    selectChat(reading ? sessions.querySelector('[data-chat="reading"]')
      : release?.checked ? sessions.querySelector('[data-chat="release"]') : rows[0]);
  }

  for (const row of rows) {
    row.addEventListener('click', () => {
      selectChat(row);
      sessions.hidePopover();
    });
  }
  release?.addEventListener('change', () => {
    if (['#reading-list', '#compact-reading-list'].includes(location.hash)) location.hash = 'chat';
    else syncExample();
  });
  releasePanel?.addEventListener('change', () => {
    if (!document.querySelector('.compact-chat:target')) return;
    releasePanel.checked = true;
    location.hash = 'chat';
  });
  window.addEventListener('hashchange', syncExample);
  window.addEventListener('pageshow', syncExample);
}
