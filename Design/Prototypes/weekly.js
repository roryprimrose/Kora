// Offline fixture: two declared names, one pinned source and two fixed requests, not a Markdown or intent parser.
const weeklyStudy = (() => {
  const link = document.querySelector('#skills [data-item="weekly"]');
  const badge = element('span', '', 'tool-count gold');
  link.querySelector('small').before(badge);
  const issue = document.querySelector('.tool-issue');
  const request = document.querySelector('.weekly-request');
  const answer = document.querySelector('.weekly-answer');
  const saved = () => componentFiles.weekly['SKILL.md'];

  function inspect(text) {
    const header = /^---\n([\s\S]*?)\n---(?:\n|$)/.exec(text)?.[1];
    const fields = header?.split('\n').filter(line => line.startsWith('allowed-tools:')) ?? [];
    if (!fields.length) return { disabled: [], tools: [] };
    const names = fields[0].slice('allowed-tools:'.length).trim().split(/[, ]+/);
    const source = mcpWorkspace.weeklyTools();
    if (!source.tools) return { problem: source.issue, target: '#servers' };
    const tools = source.tools.filter(tool => names.includes(`mcp.${tool.name}`));
    if (fields.length !== 1 || tools.length !== names.length) return { problem: 'Check tool names', target: '#weekly' };
    return { tools, disabled: tools.filter(tool => tool.disabled), problem: source.issue, target: '#mcp-engineering' };
  }
  function summary({ disabled, problem }, includeNames = false) {
    const count = disabled?.length;
    const names = count && includeNames ? `: ${disabled.map(tool => tool.name).join(', ')}` : '';
    return [count ? `${count} tool${count === 1 ? '' : 's'} disabled${names}` : '', problem].filter(Boolean).join(' · ');
  }
  function showBadge() {
    const status = summary(inspect(saved()));
    badge.hidden = !status;
    badge.replaceChildren();
    if (status) badge.append(icon('warning'), status);
    link.setAttribute('aria-label', [items.weekly[0], status].filter(Boolean).join(', '));
  }
  function action(container, label, target) {
    const anchor = element('a', label);
    anchor.href = target;
    container.append(anchor);
  }
  function review(container, tool, done) {
    const button = element('button', `Review ${tool.name}`);
    button.onclick = () => tool.review(() => {
      showBadge();
      done();
    });
    container.append(button);
  }
  function warning(container, text) {
    const title = element('div', '', 'gold');
    title.append(icon('warning'), text);
    container.append(title);
  }
  function recovery(container, state) {
    if (state.target === '#weekly') {
      container.append(element('p', 'This example recognises only mcp.get_build and mcp.search_issues, once each.'));
      if (container === answer) action(container, 'Check Weekly update', '#weekly');
    } else if (state.target === '#servers') {
      container.append(element('p', 'Check the original Engineering entry. Another server with the same name can’t replace it.'));
      action(container, 'View MCP servers', state.target);
    } else {
      action(container, 'Review Engineering · Kora', state.target);
    }
  }
  function editor(file, text) {
    const state = file === 'SKILL.md' ? inspect(text) : { disabled: [] };
    const status = summary(state, true);
    if (!issue.hidden && status === issue.dataset.state) return;
    issue.dataset.state = status;
    issue.hidden = !status;
    issue.replaceChildren();
    if (!status) return;
    warning(issue, status);
    issue.append(element('p', 'SKILL.md · allowed-tools · Engineering (Kora)'));
    if (state.problem) recovery(issue, state);
    else {
      issue.append(element('p', `You can still save. Only tasks that need ${state.disabled.length === 1 ? 'this tool' : 'these tools'} are affected.`));
      for (const tool of state.disabled) review(issue, tool, () => {
        markChanges();
        (issue.querySelector('button') ?? document.querySelector('.paper > :not([hidden])')).focus();
      });
    }
  }
  function chat(notes) {
    request.textContent = notes ? 'Use Weekly update with just these notes: the search fix shipped. Test keyboard navigation next.'
      : 'Use Weekly update to check whether build 482 passed.';
    const state = inspect(saved());
    const build = state.tools?.find(tool => tool.name === 'get_build');
    answer.replaceChildren();
    if (off.has('weekly')) {
      warning(answer, 'Weekly update is off');
      answer.append(element('p', 'I didn’t use the skill. Check its switch in Skills.'));
      action(answer, 'View Skills', '#weekly-list');
    } else if (!state.tools) {
      warning(answer, `I couldn’t verify the tools for Weekly update. ${state.problem}.`);
      recovery(answer, state);
    } else if (notes) {
      answer.append(element('b', 'Weekly update'), element('p', 'Shipped the search fix. Next: test keyboard navigation.'),
        element('small', 'Based only on your notes. No tools used.'));
    } else if (!build) {
      warning(answer, 'Build not checked');
      answer.append(element('p', 'Weekly update doesn’t list get_build. Check allowed-tools in SKILL.md.'));
      action(answer, 'View Weekly update', '#weekly');
    } else if (state.problem || build.disabled) {
      warning(answer, 'Build not checked');
      answer.append(element('p', state.problem
        ? `Weekly update needs get_build from Engineering (Kora) to check build 482. ${state.problem}.`
        : 'Weekly update can’t check build 482 because get_build is disabled on Engineering (Kora).'));
      if (state.problem) recovery(answer, state);
      else review(answer, build, () => { chat(false); answer.focus(); });
    } else {
      answer.append(element('b', 'Build not checked'), element('p',
        'Weekly update can now request get_build. Send a new request to check build 482. The usual reviews still apply.'));
    }
  }
  function show(route) {
    showBadge();
    if (route === 'weekly-list') {
      if (link.closest('.rows').hidden) link.closest('[data-group]').querySelector('button').click();
      link.focus({ preventScroll: true });
      link.scrollIntoView({ block: 'nearest' });
    }
    if (route === 'weekly-chat' || route === 'weekly-notes') chat(route === 'weekly-notes');
  }
  return { routes: ['weekly-list', 'weekly-chat', 'weekly-notes'], show, showBadge, editor };
})();
