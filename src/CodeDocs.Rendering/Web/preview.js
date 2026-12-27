(() => {
  'use strict';
  const { $, all, make, load, prefix, notify } = window.CodeDocs;
  const panel = make('div','',document.body);
  panel.className = 'peek';
  panel.hidden = true;
  panel.setAttribute('role','region');
  panel.setAttribute('aria-label','Definition preview');
  let cards, trigger, timer;
  const enabled = () => $('#previews').checked;
  const id = a => a.hash.slice(1);
  const eligible = a => a && /^#s-[0-9a-f]{64}$/.test(a.hash) && !a.closest('.peek,pre:not(.declaration)') &&
    /\/types\/s-[0-9a-f]{64}\.html$/.test(a.pathname);
  function close() {
    clearTimeout(timer);
    panel.hidden = true;
    trigger = null;
  }
  async function open(a, focus) {
    if (!enabled()) return;
    trigger = a;
    try {
      cards ??= load('previews').then(() => new Map(window.CodeDocsCards.map(c => [c.id,c])));
      const item = (await cards).get(id(a));
      if (!item || a !== trigger || !enabled()) return;
      panel.replaceChildren();
      make('small', item.kind + ' · ' + item.scope,panel);
      make('code',item.signature,panel);
      if (item.summary) make('p',item.summary,panel);
      make('a','Open definition',panel).href = prefix + item.url;
      if (item.counts) {
        make('small',item.counts.members + ' members',panel);
        if (item.counts.uses) make('a','Uses (' + item.counts.uses + ')',panel).href = prefix + 'uses/' + item.id + '.html';
      }
      const dismiss = make('button','Close',panel);
      dismiss.onclick = () => { close(); if (focus) a.focus(); };
      panel.hidden = false;
      const rect = a.getBoundingClientRect();
      panel.style.left = Math.max(6,Math.min(rect.left,innerWidth-panel.offsetWidth-8)) + 'px';
      panel.style.top = Math.max(6,rect.bottom+panel.offsetHeight+6 < innerHeight ? rect.bottom+3 : rect.top-panel.offsetHeight-3) + 'px';
      if (focus) dismiss.focus({preventScroll:true});
    } catch (e) { close(); notify(e.message); }
  }
  const deferClose = () => { clearTimeout(timer); timer = setTimeout(close,250); };
  panel.onpointerenter = () => clearTimeout(timer);
  panel.onpointerleave = deferClose;
  document.addEventListener('pointerover', e => {
    const a = e.target.closest('main a');
    if (e.pointerType !== 'mouse' || !eligible(a) || !enabled()) return;
    clearTimeout(timer);
    timer = setTimeout(() => open(a,false),350);
  });
  document.addEventListener('pointerout', e => {
    if (eligible(e.target.closest('main a'))) deferClose();
  });
  document.addEventListener('keydown', e => {
    if (e.key === 'Escape') {
      if (panel.contains(document.activeElement)) trigger?.focus({preventScroll:true});
      close();
    }
    if (e.altKey && e.key === 'Enter' && eligible(e.target.closest('a'))) {
      e.preventDefault();open(e.target.closest('a'),true);
    }
  });
  document.addEventListener('click', e => {
    if (!e.target.closest('.peek-btn') && (!panel.contains(e.target) || e.target.closest('a'))) close();
  });
  addEventListener('scroll',close,{passive:true});
  const coarse = matchMedia('(any-pointer:coarse)');
  function touchActions() {
    close();
    all('.peek-btn').forEach(b => b.remove());
    if (!enabled() || !coarse.matches) return;
    for (const a of all('main a').filter(eligible)) {
      const b = make('button','');
      b.className = 'peek-btn';
      b.setAttribute('aria-label','Preview '+($('strong',a) || a).textContent);
      b.onclick = () => open(a,true);
      a.after(b);
    }
  }
  $('#matches')?.addEventListener('codedocs:results',touchActions);
  coarse.addEventListener('change',touchActions);
  $('#previews').addEventListener('change',touchActions);
  $('#reset').addEventListener('click',touchActions);
  touchActions();
})();
