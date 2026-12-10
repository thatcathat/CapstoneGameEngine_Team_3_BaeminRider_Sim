// 여러 시점을 한 장으로 모아 보는 확인용 도구: const { sheet } = await import('./dev-sheet.js')
export function sheet(list, cols = 4) {
  let c = document.getElementById('sheet');
  if (!c) { c = document.createElement('canvas'); c.id = 'sheet'; c.style.cssText = 'position:fixed;inset:0;width:100vw;height:100vh;z-index:99'; document.body.append(c); }
  c.width = innerWidth; c.height = innerHeight; const g = c.getContext('2d'), w = c.width / cols, h = c.height / Math.ceil(list.length / cols);
  list.forEach((q, i) => {
    window.V.shot(...q); const s = window.V.stage.canvas, k = Math.max(w / s.width, h / s.height), sw = w / k, sh = h / k, x = (i % cols) * w, y = Math.floor(i / cols) * h;
    g.drawImage(s, (s.width - sw) / 2, (s.height - sh) / 2, sw, sh, x, y, w - 2, h - 2); g.font = 'bold 15px sans-serif'; g.fillText(`${q[0]} ${q[1]} ${q[2] || ''}`, x + 6, y + 18);
  });
}
