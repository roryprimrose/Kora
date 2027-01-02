// Offline studies. Build commands when invoked, against the row or tab, not the selection.
const contextMenu = (() => {
  const popup = document.createElement('div');
  popup.className = 'context-popup';
  popup.popover = 'auto';
  popup.setAttribute('role', 'menu');
  document.body.append(popup);
  let origin, trigger, back;

  function dismiss() {
    if (!popup.matches(':popover-open')) return;
    popup.hidePopover();
    origin.focus({ preventScroll: true });
  }
  popup.onbeforetoggle = event => {
    if (event.newState === 'closed') trigger?.setAttribute('aria-expanded', 'false');
  };
  window.addEventListener('hashchange', dismiss);
  window.addEventListener('resize', dismiss);
  popup.addEventListener('keydown', event => {
    const buttons = [...popup.querySelectorAll('button:not(:disabled)')];
    const index = buttons.indexOf(document.activeElement);
    const key = event.key;
    if (key === 'ArrowDown') buttons[(index + 1) % buttons.length].focus();
    else if (key === 'ArrowUp') buttons.at(index - 1).focus();
    else if (key === 'Home') buttons[0].focus();
    else if (key === 'End') buttons.at(-1).focus();
    else if (key === 'ArrowRight' && event.target.hasAttribute('aria-haspopup')) event.target.click();
    else if (back && ['ArrowLeft', 'Escape'].includes(key)) back();
    else if (key === 'Escape' || key === 'Tab') dismiss();
    else return;
    event.stopPropagation();
    if (key !== 'Tab') event.preventDefault();
  });

  function bind(target, label, commands, more, focus = target) {
    function open(event) {
      event?.preventDefault();
      event?.stopPropagation();
      dismiss();
      // A modal makes controls outside its subtree inert, even in the top layer.
      const host = target.closest('dialog[open]') ?? document.body;
      if (popup.parentElement !== host) host.append(popup);
      origin = event?.target.closest('a,button,[tabindex]') ?? focus;
      trigger = more;
      const anchor = (event?.type === 'click' ? more : focus).getBoundingClientRect();
      const pointer = event?.type === 'contextmenu' && event.button === 2;
      const x = pointer ? event.clientX : anchor.left;
      const y = pointer ? event.clientY : anchor.bottom;
      const items = commands();
      function render(list, title, returnTo) {
        popup.replaceChildren();
        popup.setAttribute('aria-label', title);
        back = returnTo;
        for (const item of list) {
          if (!item) { popup.append(document.createElement('hr')); continue; }
          const button = document.createElement('button');
          button.type = 'button';
          button.setAttribute('role', 'menuitem');
          button.textContent = item.label;
          button.disabled = !!item.disabled;
          if (item.primary) button.className = 'default-action';
          if (item.danger) button.className = 'destructive';
          if (item.children) button.setAttribute('aria-haspopup', 'menu');
          button.onclick = () => {
            if (item.children) {
              const restore = () => {
                render(list, title);
                popup.querySelector('[aria-haspopup]').focus();
              };
              render([...item.children, null, { label: 'Back', run: restore }], item.label, restore);
            } else if (item.run === back) back();
            else {
              dismiss();
              if (target.isConnected && target.getClientRects().length) item.run();
            }
          };
          popup.append(button);
        }
        if (!popup.matches(':popover-open')) popup.showPopover({ source: focus });
        more?.setAttribute('aria-expanded', 'true');
        const maxTop = document.documentElement.clientHeight - popup.offsetHeight - 6;
        const top = y <= maxTop ? y : (pointer ? y : anchor.top) - popup.offsetHeight;
        popup.style.left = `${Math.max(6, Math.min(x, document.documentElement.clientWidth - popup.offsetWidth - 6))}px`;
        popup.style.top = `${Math.max(6, Math.min(top, maxTop))}px`;
        popup.querySelector('button:not(:disabled)').focus();
      }
      render(items, label);
    }
    target.addEventListener('contextmenu', open);
    target.addEventListener('keydown', event => {
      if (event.key === 'ContextMenu' || (event.key === 'F10' && event.shiftKey)) open(event);
    });
    focus.setAttribute('aria-keyshortcuts', 'Shift+F10');
    if (more) {
      more.setAttribute('aria-haspopup', 'menu');
      more.setAttribute('aria-expanded', 'false');
      more.addEventListener('click', open);
    }
    return open;
  }

  function button(label) {
    const more = document.createElement('button');
    more.type = 'button';
    more.textContent = '…';
    more.className = 'context-trigger';
    more.title = `${label} (Shift+F10)`;
    more.setAttribute('aria-label', label);
    return more;
  }

  function tab(tab, name, close, reveal) {
    bind(tab, name, () => {
      // Physical strip order differs from activation history.
      const tabs = [...tab.parentElement.children].filter(node => node.matches('.file-tab,.session-tab') && node.getClientRects().length);
      const index = tabs.indexOf(tab);
      const action = (label, targets) => ({ label, disabled: !targets.length, run: () => close(targets) });
      const items = [
        action('Close tab', [tab]), null,
        action('Close other tabs', tabs.filter(node => node !== tab)),
        action('Close tabs to the right', tabs.slice(index + 1)),
        action('Close tabs to the left', tabs.slice(0, index)),
        action('Close all tabs', tabs)
      ];
      if (reveal) items.push(null, { label: 'Show in file tree', run: reveal });
      return items;
    }, null, tab.firstElementChild);
  }

  function review(title, text, field) {
    const dialog = document.createElement('dialog');
    dialog.className = 'context-review';
    dialog.setAttribute('aria-label', title);
    const heading = document.createElement('h2');
    heading.textContent = title;
    const body = document.createElement('p');
    body.textContent = text;
    const note = document.createElement('small');
    note.textContent = 'Offline review only. Nothing is changed or sent.';
    const cancel = document.createElement('button');
    cancel.textContent = 'Back';
    cancel.onclick = () => dialog.close();
    dialog.onkeydown = event => {
      if (event.key !== 'Escape') return;
      event.preventDefault();
      event.stopPropagation();
      dialog.close();
    };
    dialog.append(heading, body);
    if (field) {
      const input = document.createElement('input');
      input.setAttribute('aria-label', field);
      input.placeholder = field;
      input.autocomplete = 'off';
      dialog.append(input);
    }
    dialog.append(note, cancel);
    dialog.onclose = () => dialog.remove();
    document.body.append(dialog);
    dialog.showModal();
  }

  function session(name, { done, working, permissions, rename, finish, remove }) {
    const stop = working ? 'This stops the running answer and cancels waiting messages. ' : '';
    return [
      { label: 'Rename', run: rename ?? (() => review(`Rename ${name}`, 'Only the conversation name changes.', 'New name')) },
      { label: done ? 'Restore session' : 'Mark done', run: finish ?? (() => done
        ? review(`Restore ${name}?`, 'Restoring allows new messages. It does not restore expired permissions.')
        : review(`Mark ${name} done?`, `${stop}Temporary permissions for this chat end.`)) },
      { label: 'Chat permissions…', disabled: done, run: permissions ?? (() => review(`Chat permissions · ${name}`, 'Review temporary permissions in this conversation.')) },
      null, { label: 'Delete session…', danger: true, run: remove ?? (() => review(`Delete ${name}?`,
        `${stop}This deletes the conversation and any unsent text. You can’t undo this.`)) }
    ];
  }

  return { bind, button, tab, dismiss, review, session };
})();
