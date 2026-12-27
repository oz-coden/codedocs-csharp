(() => {
  'use strict';
  const { $, all, make, notify, navigate, contents } = window.CodeDocs;
  const { headings } = contents;
  function copyButton(parent, get, label, caption) {
    const b = make('button', '', parent);
    b.className = 'copy';
    b.title = label;
    b.setAttribute('aria-label', label);
    b.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="8" y="8" width="12" height="13" rx="2"/><path d="M15 5V4a1 1 0 0 0-1-1H5a2 2 0 0 0-2 2v9a1 1 0 0 0 1 1h1"/></svg>';
    if (caption) { b.className = 'copy-md'; b.textContent = caption; }
    b.onclick = async () => {
      const text = get();
      try { await navigator.clipboard.writeText(text); notify('Copied'); }
      catch { prompt(label,text); }
    };
  }
  for (const pre of all('pre')) {
    const shell = make('div','');
    shell.className = 'snippet';
    pre.replaceWith(shell);
    shell.append(pre);
    copyButton(shell, () => pre.textContent, 'Copy code');
  }
  for (const heading of headings)
    copyButton(heading.matches('article') ? $('h3',heading) : heading,
      () => new URL('#' + heading.id,location.href).href, 'Copy link');
  // Use the original code text, without headings, line controls or preview buttons.
  const type = $('main > .snippet .declaration code');
  if (type && $('main h1 .tag')) {
    const rows = all('.members tbody tr');
    const title = $('.crumb').textContent.trim();
    const typeSummary = $('main h1').dataset.summary;
    const comment = text => '// ' + text.replace(/[\r\n\u0085\u2028\u2029]+/g,' ');
    function markdown(selected) {
      const lines = [comment(title)];
      if (typeSummary) lines.push(comment(typeSummary));
      lines.push(type.textContent);
      for (const row of selected) {
        const summary = row.lastElementChild.textContent.trim();
        lines.push('');
        if (summary) lines.push(comment(summary));
        lines.push($('.declaration code', document.getElementById(row.dataset.target)).textContent);
      }
      const text = lines.join('\n');
      const tick = String.fromCharCode(96);
      const longest = (text.match(/\x60+/g) || []).reduce((n,run) => Math.max(n,run.length),2);
      const fence = tick.repeat(longest + 1);
      return fence + 'csharp\n' + text + '\n' + fence;
    }
    copyButton($('main h1'), () => markdown(rows.filter(row => !row.hidden)),
      'Copy type and visible members as Markdown','Copy Markdown');
    for (const row of rows) {
      const article = document.getElementById(row.dataset.target);
      copyButton($('h3',article), () => markdown([row]),'Copy member as Markdown','MD');
    }
  }
  navigate();
  const hex = $('#hex');
  if (hex) hex.onchange = () => {
    for (const code of all('[data-hex]')) {
      code.dataset.dec ??= code.textContent;
      code.textContent = hex.checked ? code.dataset.hex : code.dataset.dec;
    }
  };
})();
