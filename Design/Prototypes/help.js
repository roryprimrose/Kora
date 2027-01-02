// Only the fixed article samples are searchable. Keep typed text out of URLs and storage.
(() => {
  const byId = id => document.getElementById(id);
  const catalogue = byId('help-pages').content;
  const pages = [...catalogue.querySelectorAll('article')];
  const search = byId('help-search');
  const compact = document.querySelector('.compact-search');
  const browse = byId('browse-help');
  const list = byId('help-list');
  const topics = byId('help-topics');
  const results = byId('help-results');
  const count = byId('help-count');
  const dialog = byId('chat-help');
  const example = new URLSearchParams(location.search).get('help');
  const title = page => page.querySelector('h1');
  const destination = link => new URLSearchParams(link.search).get('help');
  const pageFor = id => catalogue.getElementById(id)?.closest('article');
  const pageLinks = new Map();

  function linkTo(heading, text = heading.textContent) {
    const link = document.createElement('a');
    link.href = `?help=${heading.id}#help`;
    link.textContent = text;
    return link;
  }

  let group;
  for (const page of pages) {
    if (group?.querySelector('summary').textContent !== page.dataset.group) {
      group = document.createElement('details');
      group.open = true;
      const summary = document.createElement('summary');
      summary.append(browse.firstElementChild.cloneNode(true), page.dataset.group);
      group.append(summary);
      topics.append(group);
    }
    const link = linkTo(title(page));
    group.append(link);
    pageLinks.set(page, link);
  }

  function bestMatch(page, terms) {
    const includes = (element, term) => element.textContent.toLowerCase().includes(term);
    if (!terms.every(term => includes(page, term))) return null;
    const remaining = terms.filter(term => !includes(title(page), term));
    let best = title(page);
    let score = 0;
    for (const section of page.querySelectorAll('section')) {
      const heading = section.querySelector('h2');
      const matches = remaining.filter(term => includes(section, term)).length;
      const inHeading = remaining.filter(term => includes(heading, term)).length;
      const weight = matches * (remaining.length + 1) + inHeading;
      if (weight > score) {
        best = heading;
        score = weight;
      }
    }
    return best;
  }

  function select(page) {
    list.querySelector('[aria-current]')?.removeAttribute('aria-current');
    const link = topics.hidden ? [...results.children].find(row => pageFor(destination(row)) === page) : pageLinks.get(page);
    link?.setAttribute('aria-current', 'page');
    if (!topics.hidden) pageLinks.get(page).parentElement.open = true;
  }

  function filter() {
    const terms = [...new Set(search.value.toLowerCase().split(/\s+/).filter(Boolean))];
    topics.hidden = terms.length > 0;
    results.replaceChildren();
    if (terms.length) {
      const matches = pages.map(page => ({ page, heading:bestMatch(page, terms) })).filter(match => match.heading);
      const rank = ({ heading }) => terms.filter(term => heading.textContent.toLowerCase().includes(term)).length;
      for (const { page, heading } of matches.sort((a, b) => rank(b) - rank(a))) {
        const link = linkTo(heading, title(page).textContent);
        const hint = document.createElement('span');
        hint.textContent = heading === title(page) ? page.dataset.group : heading.textContent;
        link.append(hint);
        results.append(link);
      }
    }
    const n = results.childElementCount;
    count.textContent = !terms.length ? '' : n ? `${n} ${n === 1 ? 'page' : 'pages'} found`
      : 'No pages match. Try fewer words or clear the search to browse all topics.';
    browse.lastElementChild.textContent = terms.length ? `Help results for “${search.value.trim()}” (${n})` : 'Browse help';
    select(guide.page);
    list.scrollTop = 0;
  }

  function expand(open) {
    browse.setAttribute('aria-expanded', String(open));
  }

  function reader(host) {
    const scroll = host.querySelector('.help-scroll');
    const back = host.querySelector('.help-back');
    const full = host !== dialog;
    const stack = [];
    let page;

    function show(next, id, focus = true) {
      page = next;
      const article = page.cloneNode(true);
      const headings = [...article.querySelectorAll('h1,h2')];
      // Both readers can be mounted at once. Only the sample template owns the IDs.
      const target = headings.find(heading => heading.id === id);
      if (headings.length >= 4 && page !== pages[0]) {
        const index = document.createElement('nav');
        index.className = 'help-index';
        index.setAttribute('aria-label', 'On this page');
        index.append(...headings.slice(1).map(heading => linkTo(heading)));
        article.querySelector('section').before(index);
      }
      for (const heading of headings) {
        heading.removeAttribute('id');
        heading.tabIndex = -1;
      }
      scroll.replaceChildren(article);
      host.querySelector('.help-group').textContent = page.dataset.group;
      back.hidden = !stack.length;
      if (full) select(page);
      scroll.scrollTop = 0;
      if (!focus) return;
      target.focus({ preventScroll:true });
      if (target !== title(article)) {
        scroll.scrollTop = target.getBoundingClientRect().top - scroll.getBoundingClientRect().top - 16;
      }
    }

    host.addEventListener('click', event => {
      const link = event.target.closest('a');
      if (!link) return;
      event.preventDefault();
      const id = destination(link);
      const next = pageFor(id);
      if (!next) {
        host.querySelector('.help-group').textContent = 'Section not found. Go back or choose another topic.';
        return;
      }
      const fromList = list.contains(link);
      stack.push({ page, top:scroll.scrollTop, query:search.value, listTop:list.scrollTop,
        fromList, index:[...(fromList ? list : scroll).querySelectorAll('a')].indexOf(link),
        expanded:browse.getAttribute('aria-expanded') === 'true' });
      if (full) expand(false);
      show(next, id);
    });

    back.onclick = () => {
      const entry = stack.pop();
      show(entry.page, null, false);
      if (full) {
        search.value = entry.query;
        filter();
        expand(entry.expanded);
        list.scrollTop = entry.listTop;
      }
      scroll.scrollTop = entry.top;
      const origin = (entry.fromList ? list : scroll).querySelectorAll('a')[entry.index];
      (origin.offsetWidth ? origin : browse).focus({ preventScroll:true });
    };
    host.addEventListener('keydown', event => {
      if (event.key === ' ' && event.target.matches('a')) {
        event.preventDefault();
        event.target.click();
      }
    });
    return {
      get page() { return page; },
      start(id, focus) {
        stack.length = 0;
        show(pageFor(id), id, focus);
      }
    };
  }

  const guide = reader(document.querySelector('.help-view'));
  const contextual = reader(dialog);
  dialog.onkeydown = event => {
    if (event.key === 'Escape') {
      event.preventDefault();
      dialog.close();
    }
  };
  function clear() {
    search.value = '';
    filter();
    expand(false);
    search.focus();
  }
  search.nextElementSibling.onclick = clear;
  search.oninput = () => {
    filter();
    expand(true);
  };
  search.onkeydown = event => {
    if (event.isComposing) return;
    if (event.key === 'Escape' && search.value) {
      event.preventDefault();
      clear();
    }
    if (['ArrowDown','Enter'].includes(event.key) && topics.hidden && results.firstElementChild) {
      event.preventDefault();
      expand(true);
      if (event.key === 'Enter') results.firstElementChild.click();
      else results.firstElementChild.focus();
    }
  };
  results.onkeydown = event => {
    if (!['ArrowDown','ArrowUp'].includes(event.key)) return;
    event.preventDefault();
    const row = event.target.closest('a');
    if (event.key === 'ArrowUp') (row.previousElementSibling ?? search).focus();
    else row.nextElementSibling?.focus();
  };
  browse.onclick = () => expand(browse.getAttribute('aria-expanded') !== 'true');
  compact.addEventListener('toggle', () => {
    if (location.hash === '#help' && compact.open) search.focus();
  });

  const quick = byId('quick-review');
  const chip = document.querySelector('.chat [data-chat-permissions]');
  const explain = linkTo(catalogue.getElementById('levels'));
  const citation = byId('help-citation');
  const passage = catalogue.getElementById(destination(citation));
  citation.previousElementSibling.replaceWith(passage.nextElementSibling.cloneNode(true));
  quick.addEventListener('beforetoggle', event => {
    if (event.newState === 'open') quick.querySelector('p').after(explain);
  });
  for (const link of [explain, citation]) {
    link.onclick = event => {
      event.preventDefault();
      if (link === explain) quick.hidePopover();
      dialog.querySelector('footer button').textContent = link === explain ? 'Return to permissions' : 'Back to answer';
      dialog.onclose = () => {
        if (link === explain && chip.offsetWidth) chip.click();
        link.focus({ preventScroll:true });
      };
      dialog.showModal();
      contextual.start(destination(link), true);
    };
  }

  function navigate() {
    if (location.hash !== '#help') return;
    if (!guide.page) {
      const id = pageFor(example) ? example : 'guide';
      guide.start(id, id !== 'guide');
      if (example === 'microphone' || example === 'empty') {
        search.value = example === 'empty' ? 'purple telescope' : 'microphone';
        search.oninput();
        if (compact.offsetWidth) compact.open = true;
      }
    }
  }
  window.addEventListener('hashchange', navigate);
  window.addEventListener('pageshow', () => {
    navigate();
    if (example === 'review' && location.hash === '#chat') {
      chip.focus();
      chip.click();
    }
  }, { once:true });
})();
