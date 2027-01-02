(() => {
  const byId = id => document.getElementById(id);
  const picker = byId('knowledge-picker');
  const question = byId('sample-question');
  const howTo = byId('help-question');
  const askAgain = byId('new-question');
  const result = byId('knowledge-result');
  const blocked = byId('knowledge-blocked');
  const chip = document.querySelector('.scope-chip');
  const send = document.querySelector('.knowledge-send');
  const sample = new URLSearchParams(location.search);
  let limit;
  let sentLimit;
  let askingAboutKora = false;

  const sources = Array.from(document.querySelectorAll('.sources [data-source]'), row => {
    const name = row.querySelector('.name').textContent;
    const toggle = row.querySelector('.toggle');
    if (!row.hasAttribute('data-built-in')) {
      const menu = byId('source-menu').content.cloneNode(true);
      menu.querySelector('summary').setAttribute('aria-label', `Actions for ${name}`);
      toggle.before(menu);
    }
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
      location.hash = questionRoute();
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

  function questionRoute() {
    return askingAboutKora ? '#ask-kora' : '#knowledge-question';
  }

  function showAnswer() {
    const candidates = sentLimit ? [sentLimit] : sources;
    const ready = candidates.filter(source => !source.option.disabled);
    const text = askingAboutKora ? howTo.value.trim() : question.textContent;
    const normalize = value => value.toLowerCase().replace(/\?$/, '');
    const supported = !askingAboutKora || normalize(text) === normalize(howTo.defaultValue);
    const match = supported && ready.some(source => source.id === (askingAboutKora ? 'help' : 'handbook'));
    result.querySelector('.user span').textContent = text;
    const scope = result.querySelector('.user .meta');
    scope.hidden = !sentLimit;
    if (sentLimit) scope.textContent = `${sentLimit.name} only`;
    byId('handbook-answer').hidden = !match || askingAboutKora;
    byId('help-answer').hidden = !match || !askingAboutKora;
    byId('knowledge-miss').hidden = match;
    if (!match) {
      let message;
      if (sentLimit?.option.disabled) message = `${sentLimit.name} isn’t available. I didn’t search another source.`;
      else if (sentLimit) message = `I couldn’t find an answer in ${sentLimit.name}. I didn’t search other sources. Check the source or ask again without a limit.`;
      else if (askingAboutKora && !ready.some(source => source.id === 'help')) {
        message = 'Kora Help is off. I couldn’t find an answer in the available sources. Turn on Kora Help in Knowledge sources or read the guide from Help.';
      } else if (askingAboutKora) message = 'This study only answers the sample question. Ask “How do I rename a conversation?” or browse Help.';
      else message = ready.length ? `I couldn’t find a code review policy in ${ready.map(source => source.name).join(', ')}.`
        : 'No enabled source is ready to search. Turn on an indexed folder or wait for its update to finish.';
      byId('knowledge-miss').querySelector('p').textContent = message;
    }
    result.focus();
  }

  function showExample() {
    if (!byId(location.hash.slice(1))?.classList.contains('knowledge-state')) return;
    const answer = ['#knowledge-answer', '#kora-answer'].includes(location.hash);
    picker.hidden = location.hash !== '#knowledge-scope';
    if (picker.hidden) askingAboutKora = ['#ask-kora', '#kora-answer'].includes(location.hash);
    picker.querySelector('a').hash = questionRoute();
    askAgain.hash = questionRoute();
    result.hidden = !answer;
    question.hidden = answer || askingAboutKora;
    howTo.hidden = answer || !askingAboutKora;
    byId('help-follow-up').hidden = !answer || !askingAboutKora;
    byId('help-example').hidden = !askingAboutKora || answer;
    askAgain.hidden = !answer;
    chip.hidden = answer || !limit;
    if (limit) {
      chip.querySelector('span').textContent = `${limit.name} only · This message`;
      chip.ariaLabel = `Remove search limit: ${limit.name}`;
      blocked.querySelector('span').textContent = `${limit.name} is ${limit.state.textContent.toLowerCase()}. No other source will be searched.`;
    }
    blocked.hidden = answer || !limit?.option.disabled;
    send.disabled = answer || !blocked.hidden || !picker.hidden || (askingAboutKora && !howTo.value.trim());
    if (!picker.hidden) {
      picker.querySelector('a').focus();
    } else if (answer) {
      showAnswer();
    } else {
      sentLimit = null;
      (!blocked.hidden ? chip : askingAboutKora ? howTo : send).focus();
    }
  }

  howTo.oninput = () => { send.disabled = !blocked.hidden || !picker.hidden || !howTo.value.trim(); };
  askAgain.onclick = () => { howTo.value = howTo.defaultValue; };
  send.onclick = () => {
    sentLimit = limit;
    limit = null;
    location.hash = askingAboutKora ? 'kora-answer' : 'knowledge-answer';
  };
  chip.onclick = () => {
    limit = null;
    showExample();
  };
  document.addEventListener('keydown', event => {
    if (!event.defaultPrevented && event.key === 'Escape' && location.hash === '#knowledge-scope') location.hash = questionRoute();
  });
  const excerpts = byId('handbook-excerpt').querySelectorAll('.excerpt');
  document.querySelectorAll('.citation').forEach((button, index) => {
    button.onclick = () => excerpts.forEach((excerpt, i) => excerpt.classList.toggle('selected', i === index));
  });
  updateSources();
  window.addEventListener('hashchange', showExample);
  showExample();
})();
