(() => {
  const panel = document.querySelector('.settings');
  const nav = panel.querySelector('nav');
  const browse = document.getElementById('browse-settings');
  const results = document.getElementById('setting-results');
  const heading = document.getElementById('setting-path');
  const count = document.getElementById('setting-count');
  const empty = results.querySelector('.empty');
  const search = document.getElementById('settings-search');
  const compact = document.querySelector('.compact-search');
  const params = new URLSearchParams(location.search);
  const all = nav.querySelector('a');
  all.href = 'workbench.html#settings';
  const scopes = [all];
  const rows = [];
  const slug = name => name.toLowerCase().replace(/ & /g, ' ').replaceAll(' ', '-');
  const linkTo = link => {
    const copy = link.cloneNode(true);
    copy.removeAttribute('aria-current');
    return copy;
  };
  const arrow = () => browse.querySelector('svg').cloneNode(true);
  let selected = all;
  const openMenu = () => results.querySelector('details[open]');

  function sectionLink(link, path, title) {
    link.textContent = title;
    link.dataset.scope = path;
    link.href = `?settings=${path}#settings`;
    scopes.push(link);
    return link;
  }

  function expand(page, open) {
    page.toggle.setAttribute('aria-expanded', String(open));
    page.children.hidden = !open;
  }

  const pages = [...results.querySelectorAll('[data-page]')].map(section => {
    const name = section.dataset.page;
    const path = slug(name);
    const branch = document.getElementById('setting-branch').content.cloneNode(true);
    const page = {
      header: branch.querySelector('.branch'),
      toggle: branch.querySelector('button'),
      link: sectionLink(branch.querySelector('a'), path, name),
      children: branch.querySelector('.children')
    };
    page.children.id = `groups-${path}`;
    page.children.setAttribute('role', 'group');
    page.children.setAttribute('aria-label', name);
    page.toggle.setAttribute('aria-controls', page.children.id);
    page.toggle.setAttribute('aria-label', `${name} sections`);
    page.toggle.onclick = () => expand(page, page.children.hidden);
    expand(page, path === 'appearance');
    nav.append(branch);
    page.groups = [...section.querySelectorAll('[data-group]')].map(list => {
      const title = list.dataset.group;
      const link = sectionLink(document.createElement('a'), `${path}.${slug(title)}`, title);
      page.children.append(link);
      const label = document.createElement('h2');
      label.className = 'label group';
      list.before(label);
      const entries = [...list.querySelectorAll('.setting')].map(form => {
        const name = form.querySelector('.name').textContent;
        const actions = document.getElementById('setting-actions').content.cloneNode(true);
        const summary = actions.querySelector('summary');
        actions.querySelector('details').name = 'setting-actions';
        summary.setAttribute('aria-label', `${name} actions`);
        summary.title = `${name} actions`;
        actions.querySelector('[type=button]').onclick = async () => {
          const status = form.querySelector('[role=status]');
          try {
            await navigator.clipboard.writeText(form.dataset.id);
            status.textContent = 'Setting ID copied.';
          } catch (error) {
            if (!(error instanceof DOMException) && navigator.clipboard) throw error;
            status.textContent = `Couldn’t copy. Select the ID here: ${form.dataset.id}`;
          }
        };
        form.querySelector('.line').append(actions);
        form.onreset = () => {
          form.querySelector('details').open = false;
          summary.focus();
          queueMicrotask(() => {
            const input = form.querySelector(':checked, input, select');
            input.dispatchEvent(new Event('input', { bubbles: true }));
            input.dispatchEvent(new Event('change', { bubbles: true }));
          });
        };
        return { form, name: name.toLowerCase(), path: `${section.dataset.page} ${title}` };
      });
      rows.push(...entries);
      return { link, label, entries };
    });
    return page;
  });

  results.addEventListener('toggle', event => {
    const menu = event.target;
    if (!menu.open) return;
    menu.querySelector('[role=status]').textContent = '';
    const popup = menu.querySelector('.popup');
    popup.classList.toggle('above', results.getBoundingClientRect().bottom - menu.getBoundingClientRect().bottom < 145);
  }, true);
  document.addEventListener('click', event => {
    const menu = openMenu();
    if (menu && !menu.contains(event.target)) menu.open = false;
  });
  panel.addEventListener('keydown', event => {
    if (event.key !== 'Escape') return;
    const menu = openMenu();
    if (menu) {
      menu.querySelector('summary').focus();
      menu.open = false;
    } else if (browse.offsetWidth && browse.getAttribute('aria-expanded') === 'true') {
      browse.setAttribute('aria-expanded', 'false');
      browse.focus();
    }
  });

  function matchesWords(row, words) {
    const form = row.form;
    const input = form.querySelector('input:checked, input:not([type=radio]), select');
    const value = input.type === 'checkbox' ? (input.checked ? 'on' : 'off') : input.value;
    const text = [row.path, row.name, form.dataset.id, form.dataset.keywords, form.querySelector('.sub').textContent,
      value, form.querySelector('output')?.value].join(' ').toLowerCase();
    return words.every(word => text.includes(word));
  }

  function render(newQuery = false) {
    const query = search.value.trim().toLowerCase();
    const words = query.split(/\s+/);
    const exact = rows.find(row => row.form.dataset.id === query || row.name === query);
    const scope = scopes.find(link => `settings.${link.dataset.scope}` === query ||
      (!link.dataset.scope.includes('.') && link.textContent.toLowerCase() === query));
    if (newQuery && (scope || exact)) selected = scope || all;
    let total = 0;
    let shown = 0;
    heading.replaceChildren(selected.textContent);
    for (const page of pages) {
      let pageMatches = false;
      const active = selected === page.link || page.children.contains(selected);
      if (active && selected !== page.link) heading.prepend(linkTo(page.link), arrow());
      for (const group of page.groups) {
        const inScope = selected === all || selected === page.link || selected === group.link;
        let matches = 0;
        let visible = 0;
        for (const row of group.entries) {
          // Caption rows still belong to the public presentation namespace.
          const inNamespace = scope && row.form.dataset.id.startsWith(`${query}.`);
          const found = !query || (exact ? row === exact : scope
            ? [all, page.link, group.link].includes(scope) || inNamespace
            : !query.includes('.') && matchesWords(row, words));
          if (found) matches++;
          row.form.hidden = !found || !(inScope || (inNamespace && selected === scope));
          if (!row.form.hidden) visible++;
        }
        total += matches;
        shown += visible;
        group.link.hidden = !matches;
        pageMatches ||= !!matches;
        group.label.hidden = !visible || selected === group.link;
        if (!group.label.hidden) {
          group.label.replaceChildren(linkTo(group.link));
          if (selected === all) group.label.prepend(linkTo(page.link), arrow());
        }
      }
      page.header.hidden = !pageMatches;
      if (newQuery) expand(page, query ? pageMatches : page.wasOpen || active);
    }
    for (const link of scopes) {
      if (selected === link) link.setAttribute('aria-current', 'page');
      else link.removeAttribute('aria-current');
    }
    count.textContent = `${shown} sample setting${shown === 1 ? '' : 's'}`;
    if (query) count.textContent = shown === total ? `${shown} match${shown === 1 ? '' : 'es'}` : `${shown} of ${total} matches`;
    if (query && !search.offsetWidth) count.textContent += ` · “${search.value.trim()}”`;
    empty.hidden = shown > 0;
    if (!shown) {
      empty.textContent = total ? 'No matches here. See matches in ' : 'No sample settings match. Clear the search or try another word.';
      if (total) empty.append(linkTo(all), '.');
    }
  }

  function navigate(link) {
    selected = scopes.find(item => item.dataset.scope === link.dataset.scope);
    const page = pages.find(item => item.link === selected || item.children.contains(selected));
    if (page) expand(page, true);
    const url = new URL(location.href);
    url.searchParams.delete('appearance');
    url.searchParams.delete('settings-search');
    if (selected === all) url.searchParams.delete('settings');
    else url.searchParams.set('settings', selected.dataset.scope);
    history.replaceState(history.state, '', url);
    render();
    results.scrollTop = 0;
    if (browse.offsetWidth || !nav.contains(link)) {
      browse.setAttribute('aria-expanded', 'false');
      heading.focus({ preventScroll: true });
    }
  }
  panel.onclick = event => {
    const link = event.target.closest('a[data-scope]');
    if (!link || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    navigate(link);
  };
  browse.onclick = () => browse.setAttribute('aria-expanded', String(!nav.offsetWidth));
  nav.onkeydown = event => {
    const links = scopes.filter(link => link.offsetWidth);
    const current = event.target;
    const page = pages.find(item => item.header.contains(current) || item.children.contains(current));
    const index = links.indexOf(current.matches('button') ? page.link : current);
    if (event.key === 'ArrowRight' && page) {
      if (page.children.hidden) expand(page, true);
      else if (page.header.contains(current)) page.children.querySelector('a:not([hidden])')?.focus();
    } else if (event.key === 'ArrowLeft' && page) {
      if (page.children.contains(current)) page.link.focus();
      else expand(page, false);
    } else if (event.key === 'ArrowDown') links[index + 1]?.focus();
    else if (event.key === 'ArrowUp') links[index - 1]?.focus();
    else if (event.key === 'Home') all.focus();
    else if (event.key === 'End') links.at(-1).focus();
    else return;
    event.preventDefault();
  };

  let filtering = false;
  search.oninput = () => {
    if (!filtering) for (const page of pages) page.wasOpen = !page.children.hidden;
    filtering = !!search.value.trim();
    render(true);
    results.scrollTop = 0;
  };
  function clear() {
    search.value = '';
    search.oninput();
    search.focus();
  }
  search.nextElementSibling.onclick = clear;
  search.onkeydown = event => {
    if (event.key === 'Escape' && search.value) {
      event.preventDefault();
      clear();
    }
  };
  compact.addEventListener('toggle', () => {
    if (location.hash !== '#settings') return;
    if (compact.open) search.focus();
    render();
  });
  matchMedia('(max-width: 760px)').addEventListener('change', () => {
    if (filtering) render();
  });
  results.onchange = event => {
    if (!filtering) return;
    render();
    if (event.target.closest('.setting').hidden) {
      (search.offsetWidth ? search : compact.querySelector('summary')).focus();
    }
  };
  const example = params.get('appearance');
  const initial = example ? `appearance.${['always', 'timeout'].includes(example) ? 'response-window' : 'theme-and-reading'}` : params.get('settings');
  selected = scopes.find(link => link.dataset.scope === initial) || all;
  for (const page of pages) {
    if (selected !== all) expand(page, selected === page.link || page.children.contains(selected));
  }
  search.value = params.get('settings-search') || '';
  if (search.value) {
    if (compact.offsetWidth && location.hash === '#settings') compact.open = true;
    search.oninput();
  } else render();
})();
