/** For the check() of a chart's scene: a sentence for each word that stands outside of its drawing or on another word. */
export function apart(): string[] {
  const wrong: string[] = [];
  for (const chart of document.querySelectorAll('svg.wl-chart')) {
    const room = chart.getBoundingClientRect(), words = [...chart.querySelectorAll('text')].map((t) => ({ text: t.textContent, at: t.getBoundingClientRect() }));
    for (const [i, a] of words.entries()) {
      if (a.at.left < room.left - 1 || a.at.right > room.right + 1 || a.at.top < room.top - 6 || a.at.bottom > room.bottom + 1) wrong.push(`"${a.text}" stands outside of the chart`);
      for (const b of words.slice(i + 1)) if (Math.min(a.at.right, b.at.right) - Math.max(a.at.left, b.at.left) > 1 && Math.min(a.at.bottom, b.at.bottom) - Math.max(a.at.top, b.at.top) > 4) wrong.push(`"${a.text}" and "${b.text}" cover each other`);
    }
  }
  return wrong;
}
