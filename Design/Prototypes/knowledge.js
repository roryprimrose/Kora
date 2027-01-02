(() => {
  const byId = id => document.getElementById(id);
  const picker = byId('knowledge-picker');
  const question = byId('sample-question');
  const result = byId('knowledge-result');
  const blocked = byId('knowledge-blocked');
  const chip = document.querySelector('.scope-chip');
  const send = document.querySelector('.knowledge-send');
  const sample = new URLSearchParams(location.search);
  let limit;
  let sentLimit;

  const sources = Array.from(document.querySelectorAll('.sources [data-source]'), row => {
    const name = row.querySelector('.name').textContent;
    const toggle = row.querySelector('.toggle');
    const menu = byId('source-menu').content.cloneNode(true);
    menu.querySelector('summary').setAttribute('aria-label', `Actions for ${name}`);
    toggle.before(menu);
    toggle.setAttribute('aria-label', `Automatically search ${name} on this device`);
    const option = document.createElement('button');
    const state = document.createElement('small');
    option.append(name, state);
    byId('knowledge-options').append(option);
    const source = { name, id: row.dataset.source, toggle, option, state, unavailable: row.dataset.unavailable };
    if (sample.has('enabled')) {
      toggle.ariaChecked = String(!toggle.disabled && sample.get('enabled').split(',').includes(source.id));
    }
    toggle.onclick = () => {
      toggle.ariaChecked = String(toggle.ariaChecked !== 'true');
      updateSources();
    };
    option.onclick = () => {
      limit = source;
      location.hash = 'knowledge-question';
    };
    return source;
  });

  function updateSources() {
    const enabled = sources.filter(source => source.toggle.ariaChecked === 'true');
    for (const source of sources) {
      const on = enabled.includes(source);
      source.toggle.classList.toggle('off', !on);
      source.state.textContent = source.unavailable || (on ? 'Ready' : 'Off');
      source.option.disabled = !on || !!source.unavailable;
    }
    const ready = sources.filter(source => !source.option.disabled);
    document.querySelector('.sources .foot span').textContent =
      `${sources.length} sources · ${enabled.length} on · ${ready.length} ready to search`;
    // Carry only sample switch choices through the separate + study, including all off.
    const add = document.querySelector('.prompt-add a');
    add.search = new URLSearchParams({ enabled: enabled.map(source => source.id).join(',') });
  }

  function showExample() {
    if (!byId(location.hash.slice(1))?.classList.contains('knowledge-state')) return;
    const answer = location.hash === '#knowledge-answer';
    picker.hidden = location.hash !== '#knowledge-scope';
    result.hidden = !answer;
    question.hidden = answer;
    byId('new-question').hidden = !answer;
    chip.hidden = answer || !limit;
    if (limit) {
      chip.querySelector('span').textContent = `${limit.name} only · This message`;
      chip.ariaLabel = `Remove search limit: ${limit.name}`;
      blocked.querySelector('span').textContent = `${limit.name} is ${limit.state.textContent.toLowerCase()}. No other source will be searched.`;
    }
    blocked.hidden = answer || !limit?.option.disabled;
    send.disabled = answer || !blocked.hidden || !picker.hidden;
    if (!picker.hidden) {
      picker.querySelector('a').focus();
    } else if (answer) {
      const candidates = sentLimit ? [sentLimit] : sources;
      const ready = candidates.filter(source => !source.option.disabled);
      const match = ready.some(source => source.id === 'handbook');
      result.querySelector('.user span').textContent = question.textContent;
      const scope = result.querySelector('.user .meta');
      scope.hidden = !sentLimit;
      if (sentLimit) scope.textContent = `${sentLimit.name} only`;
      byId('handbook-answer').hidden = !match;
      byId('knowledge-miss').hidden = match;
      byId('knowledge-miss').querySelector('p').textContent = ready.length
        ? `I couldn’t find a code review policy in ${ready.map(source => source.name).join(', ')}.`
        : sentLimit ? `${sentLimit.name} isn’t available. I didn’t search another source.`
          : 'No enabled source is ready to search. Turn on an indexed folder or wait for its update to finish.';
      result.focus();
    } else {
      sentLimit = null;
      (send.disabled ? chip : send).focus();
    }
  }

  send.onclick = () => {
    sentLimit = limit;
    limit = null;
    location.hash = 'knowledge-answer';
  };
  chip.onclick = () => {
    limit = null;
    showExample();
  };
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && location.hash === '#knowledge-scope') location.hash = 'knowledge-question';
  });
  const excerpts = byId('handbook-excerpt').querySelectorAll('.excerpt');
  document.querySelectorAll('.citation').forEach((button, index) => {
    button.onclick = () => excerpts.forEach((excerpt, i) => excerpt.classList.toggle('selected', i === index));
  });
  updateSources();
  window.addEventListener('hashchange', showExample);
  showExample();
})();
