// Keep the public grammar aligned with ApiQuery.cs. Only execute patterns in a worker.
function compileQuery(input, allowRegex = false) {
  const source = input.trim();
  if (source.length > 2048) throw Error('Query limit: 2048 characters');
  const tokens = [];
  const read = /\s*(?:([a-zA-Z]+):)?((?:AND|OR|NOT)(?=\()|\/(?:\\.|[^\/\\])*\/i?|"[^"]*"|[^\s()"/:]+\([^()]*\)|[^\s()"/:]+|[()])/y;
  let at = 0;
  while (at < source.length) {
    read.lastIndex = at;
    const m = read.exec(source);
    if (!m || tokens.length >= 128) throw Error('Invalid or excessive input at ' + at);
    if (m[2].startsWith('/') && read.lastIndex < source.length && !/[\s)]/.test(source[read.lastIndex]))
      throw Error('Unsupported regex flags at ' + read.lastIndex);
    tokens.push({field:(m[1] || '').toLowerCase(), value:m[2], pos:at});
    at = read.lastIndex;
  }
  const lower = s => s.toLowerCase();
  const fields = ['name','kind','project','namespace','scope','summary','signature','returns','param','static','async','obsolete','implicit','generated','documented','extends','implements','attribute'];
  function term({field,value,pos}) {
    if (field && !fields.includes(field)) throw Error('Unknown field at ' + pos + ': ' + field);
    let pattern = null;
    if (value.startsWith('/')) {
      if (!allowRegex) throw Error('Regex requires a background worker');
      const raw = value.slice(1,value.lastIndexOf('/'));
      if (raw.length > 256 || /\(\?|\\[1-9kpPuUxX]|\{\d{4}/.test(raw)) throw Error('Unsupported regex at ' + pos);
      try { pattern = new RegExp(raw,value.endsWith('i') ? 'i' : ''); }
      catch (error) { throw Error('Invalid regex at ' + pos + ': ' + error.message); }
    }
    const q = lower(value.startsWith('"') ? value.slice(1,-1) : value);
    if (!q) throw Error('Empty term at ' + pos);
    if (!pattern && ['static','async','obsolete','implicit','generated','documented'].includes(field) && !['true','false'].includes(q))
      throw Error('Expected true or false at ' + pos);
    const exact = ['kind','static','async','obsolete','documented','returns','param','extends','implements'].includes(field);
    const matches = text => pattern ? pattern.test(text) : exact ? lower(text) === q : lower(text).includes(q);
    const qualified = {param:'fullParam', returns:'fullReturns', extends:'fullExtends', implements:'fullImplements'}[field];
    return item => {
      if (field) {
        const values = qualified ? [item[field], item[qualified]] : [item[field]];
        return values.flat().some(v => v != null && (!qualified || v !== '') && matches(String(v))) ? 1 : 0;
      }
      const full = (item.scope ? item.scope + '.' : '') + item.name;
      const call = (item.scope ? item.scope + '.' : '') + item.call;
      if (!pattern && lower(item.name) === q) return 7;
      if (!pattern && lower(full) === q) return 6;
      if (!pattern && lower(item.name).startsWith(q)) return 5;
      if (!pattern && /^[a-z]+$/.test(q)) {
        const words = item.name.match(/[A-Z]+(?=[A-Z][a-z]|$)|[A-Z]?[a-z]+/g) || [];
        let rest = q;
        for (const word of words) {
          let n = 0;
          while (n < word.length && lower(word[n]) === rest[n]) n++;
          if (!n) break;
          rest = rest.slice(n);
          if (!rest) return 4;
        }
      }
      if (matches(item.name) || matches(full)) return 3;
      if (matches(item.signature) || (item.call && (matches(item.call) || matches(call)))) return 2;
      return matches(item.summary) ? 1 : 0;
    };
  }
  let i = 0;
  const is = op => tokens[i] && !tokens[i].field && tokens[i].value === op;
  function need(op) {
    if (!is(op)) throw Error('Expected ' + op + ' at ' + (tokens[i]?.pos ?? source.length));
    i++;
  }
  function atom() {
    if (is('NOT')) { i++; const a = atom(); return e => a(e) ? 0 : 1; }
    if (is('(')) { i++; const a = or(); need(')'); return a; }
    if (i >= tokens.length || is('AND') || is('OR') || is(')')) throw Error('Expected term at ' + (tokens[i]?.pos ?? source.length));
    return term(tokens[i++]);
  }
  function and() {
    const nodes = [atom()];
    while (i < tokens.length && !is('OR') && !is(')')) {
      if (is('AND')) i++;
      nodes.push(atom());
    }
    return e => {
      let score = 0;
      for (const node of nodes) { const s = node(e); if (!s) return 0; score += s; }
      return score;
    };
  }
  function or() {
    const nodes = [and()];
    while (is('OR')) { i++; nodes.push(and()); }
    return e => Math.max(...nodes.map(fn => fn(e)));
  }
  if (!tokens.length) return () => 1;
  const match = or();
  if (i !== tokens.length) throw Error('Unexpected token at ' + tokens[i].pos);
  return match;
}
