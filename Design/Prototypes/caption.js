// Only the caption changes when previewing Maximize. Never resize or close the browser.
(() => {
  const group = document.querySelector('.window-buttons');
  const mode = group.querySelector('.window-mode');
  const widths = document.querySelectorAll('input[name="width"]');
  const close = group.querySelector('.window-close') ?? document.createElement('button');
  const minimize = document.createElement('button');
  const maximize = document.createElement('button');
  let maximized = false;

  function draw(control, label, path, size = 10) {
    control.title = label;
    control.setAttribute('aria-label', label);
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('viewBox', `0 0 ${size} ${size}`);
    svg.setAttribute('aria-hidden', 'true');
    const glyph = document.createElementNS(svg.namespaceURI, 'path');
    glyph.setAttribute('d', path);
    svg.append(glyph);
    control.replaceChildren(svg);
  }

  group.setAttribute('role', 'group');
  group.setAttribute('aria-label', 'Window controls');
  for (const control of [minimize, maximize, close]) {
    if (control instanceof HTMLButtonElement) control.type = 'button';
    if (!control.isConnected) control.setAttribute('aria-description', 'Design example only');
    control.classList.add(control === close ? 'window-close' : 'window-action');
  }
  group.append(minimize, maximize, close);
  draw(minimize, 'Minimize', 'M0 5H10');
  draw(close, 'Close', 'M0 0L10 10M10 0L0 10');

  function update() {
    const target = document.getElementById(location.hash.slice(1));
    const compact = group.hasAttribute('data-compact') || target?.matches('.compact-state,.compact-chat')
      || !!document.querySelector('input[name="width"]:checked:not(#wide)');
    if (group.dataset.compactTarget) {
      const fallback = compact ? group.dataset.expandTarget || '#chat' : group.dataset.compactTarget;
      const paired = compact ? target?.id.replace(/^compact-/, '') : `compact-${target?.id}`;
      mode.href = paired !== target?.id && document.getElementById(paired)?.matches('.target') ? `#${paired}` : fallback;
      const show = group.querySelector('.show-documents');
      if (show) show.href = compact && mode.hash !== '#chat' ? mode.href : '#decision';
    }
    if (compact) draw(mode, 'Open the workbench', 'M0 5V0H5M0 0L5 5M7 7L12 12M7 12H12V7', 12);
    else draw(mode, 'Collapse to Chat', 'M0 0L5 5M0 5H5V0M7 7L12 12M7 12V7H12', 12);
    maximize.disabled = compact;
    if (!compact && maximized) draw(maximize, 'Restore', 'M2 0H10V8M0 2H8V10H0Z');
    else draw(maximize, 'Maximize', 'M0 0H10V10H0Z');
  }
  maximize.addEventListener('click', () => {
    maximized = !maximized;
    update();
  });
  if (widths.length) {
    for (const width of widths) width.addEventListener('change', update);
    mode.addEventListener('click', () => {
      document.getElementById(maximize.disabled ? 'wide' : 'compact').click();
    });
  }
  window.addEventListener('hashchange', update);
  update();
})();
