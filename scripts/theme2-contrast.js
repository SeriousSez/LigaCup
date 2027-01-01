// Playwright expression. Resolve CSS mixes to sRGB before measuring contrast.
tokens => {
  const issues = [], root = document.documentElement;
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 1;
  const ctx = canvas.getContext('2d', {willReadFrequently:true});
  const seen = new Map();
  function rgb(value) {
    if (!seen.has(value)) {
      ctx.clearRect(0,0,1,1);
      ctx.fillStyle = value;
      ctx.fillRect(0,0,1,1);
      seen.set(value,Array.from(ctx.getImageData(0,0,1,1).data));
    }
    return seen.get(value);
  }
  function luminance(value) {
    const [r,g,b] = rgb(value).map(v => v/255).map(v=>v<=.04045?v/12.92:((v+.055)/1.055)**2.4);
    return .2126*r+.7152*g+.0722*b;
  }
  const minima = {};
  let pairs = 0, texts = 0;
  function assess(type,id,a,b,limit=4.5) {
    const x = luminance(a), y = luminance(b);
    const ratio = (Math.max(x,y)+.05)/(Math.min(x,y)+.05);
    minima[type] = Math.min(minima[type]??Infinity,ratio);
    if (ratio<limit) issues.push([id,a,b,ratio.toFixed(3)]);
  }
  const value = token=>getComputedStyle(root).getPropertyValue('--'+token).trim();
  if (tokens) {
    const pair = (a,b,limit=4.5) => {
      pairs++;
      assess(limit===3?'boundaries':'tokens',a+'/'+b,value(a),value(b),limit);
    };
    for (const bg of ['paper','surface','surface-raised','hover','selected']) {
      for (const fg of ['text','text-muted','accent','info','success','danger','warning','live']) pair(fg,bg);
      for (const fg of ['focus-ring','control-line','outlined-line']) pair(fg,bg,3);
    }
    for (const state of ['success','warning','danger','live']) pair(state,state+'-fill');
    for (const bg of ['masthead','pitch'])
      for (const fg of ['on-forest','muted-on-forest','highlight','success-inverse','warning-inverse','lime']) pair(fg,bg);
    pair('on-highlight','highlight');
    pair('wordmark-on-paper','paper');
    pair('on-solid','solid');
    pair('disabled-ink','disabled-fill');
    pair('on-forest','finished');
    pair('day-link','highlight',3);
  }
  if (root.scrollWidth>innerWidth+1) issues.push(['viewport',innerWidth,root.scrollWidth]);
  for (const panel of document.querySelectorAll('dialog[open],details[open] .items, [role=listbox]')) {
    const rect=panel.getBoundingClientRect();
    if (rect.width && (rect.left<-.5 || rect.right>innerWidth+1)) issues.push(['outside',panel.className]);
  }
  for (const button of document.querySelectorAll('[data-choice]')) {
    if (!button.offsetWidth || button.closest('details:not([open])')) continue;
    if (button.offsetHeight<44 || button.scrollWidth>button.clientWidth+1 || !button.innerText.trim())
      issues.push(['control',button.dataset.choice,button.offsetHeight,button.scrollWidth,button.clientWidth]);
  }
  for (const bar of document.querySelectorAll('.site-header .bar,.workbar')) {
    if (bar.scrollWidth>bar.clientWidth+1) issues.push(['header',bar.clientWidth,bar.scrollWidth]);
  }
  // Inspect text nodes on opaque surfaces, including controls and table cells.
  // Banner endpoints are tested above. Images and partially transparent layers need visual review.
  const scope = document.querySelector('dialog[open]') || document.body;
  const walker = document.createTreeWalker(scope,NodeFilter.SHOW_TEXT);
  while (walker.nextNode()) {
    const n=walker.currentNode, e=n.parentElement;
    if (!n.textContent.trim() || !e.offsetWidth || e.closest('.sr-only,[aria-hidden=true]') ||
        !e.checkVisibility({checkOpacity:true,checkVisibilityCSS:true})) continue;
    let bg;
    for (let el=e;el;el=el.parentElement) {
      const css=getComputedStyle(el);
      if (css.backgroundImage!=='none') break;
      const color=css.backgroundColor;
      if (rgb(color)[3]===255) { bg=color; break; }
      if (rgb(color)[3]) break;
    }
    const s=getComputedStyle(e);
    if (!bg || rgb(s.color)[3]!==255) continue;
    const px=parseFloat(s.fontSize);
    texts++;
    assess('text',e.tagName+'.'+e.className,s.color,bg,px>=24 || px>=18.67 && Number(s.fontWeight)>=700?3:4.5);
  }
  return {issues, pairs, texts, minima};
}
