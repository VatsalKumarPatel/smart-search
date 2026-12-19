import { norm } from '../model.js';

const W = 640, H = 320, M = { l: 64, r: 16, t: 16, b: 64 };

function niceStep(range, ticks) {
    const raw = range / ticks;
    const pow = 10 ** Math.floor(Math.log10(raw));
    const f = raw / pow;
    return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * pow;
}

function scale(values) {
    let lo = Math.min(0, ...values), hi = Math.max(0, ...values);
    if (lo === hi) hi = lo + 1;
    const step = niceStep(hi - lo, 5);
    lo = Math.floor(lo / step) * step;
    hi = Math.ceil(hi / step) * step;
    const ticks = [];
    for (let v = lo; v <= hi + step / 2; v += step) ticks.push(Math.round(v * 1e6) / 1e6);
    return { lo, hi, ticks };
}

const clip = (s, n) => (String(s).length > n ? `${String(s).slice(0, n - 1)}\u2026` : String(s));

function drawSvg(spec, ctx, fmt) {
    const { svg } = ctx;
    const kind = norm(spec.kind);
    const labels = spec.labels;
    const series = spec.series.map((s) => ({ name: s.name, values: labels.map((_, i) => Number(s.values?.[i]) || 0) }));
    const all = series.flatMap((s) => s.values);
    const { lo, hi, ticks } = scale(all);
    const pw = W - M.l - M.r, ph = H - M.t - M.b;
    const y = (v) => M.t + ph - ((v - lo) / (hi - lo)) * ph;
    const band = pw / labels.length;
    const x = (i) => M.l + band * i + band / 2;
    const rotate = labels.length > 8;

    const root = svg('svg', {
        viewBox: `0 0 ${W} ${H}`, class: 'ssr-chart__svg', role: 'img',
        'aria-label': spec.title || ctx.t('chart'),
    });

    for (const t of ticks) {
        root.appendChild(svg('line', { x1: M.l, x2: W - M.r, y1: y(t), y2: y(t), class: 'ssr-chart__grid' }));
        const lab = svg('text', { x: M.l - 8, y: y(t) + 4, 'text-anchor': 'end', class: 'ssr-chart__tick' });
        lab.textContent = fmt(t);
        root.appendChild(lab);
    }
    root.appendChild(svg('line', { x1: M.l, x2: W - M.r, y1: y(0), y2: y(0), class: 'ssr-chart__axis' }));

    labels.forEach((l, i) => {
        const t = svg('text', {
            x: x(i), y: H - M.b + 16, class: 'ssr-chart__tick',
            'text-anchor': rotate ? 'end' : 'middle',
            transform: rotate ? `rotate(-35 ${x(i)} ${H - M.b + 16})` : null,
        });
        t.textContent = clip(l, 14);
        root.appendChild(t);
    });

    series.forEach((s, si) => {
        const cls = `ssr-series-${(si % 6) + 1}`;
        if (kind === 'line') {
            const pts = s.values.map((v, i) => `${x(i)},${y(v)}`).join(' ');
            root.appendChild(svg('polyline', { points: pts, class: `ssr-chart__line ${cls}`, fill: 'none' }));
            s.values.forEach((v, i) => {
                root.appendChild(svg('circle', { cx: x(i), cy: y(v), r: 3.5, class: `ssr-chart__dot ${cls}` },
                    svg('title', null, `${labels[i]} \u2014 ${s.name}: ${fmt(v)}`)));
            });
        } else {
            const groupW = band * 0.7, barW = groupW / series.length;
            s.values.forEach((v, i) => {
                const x0 = x(i) - groupW / 2 + si * barW;
                const top = Math.min(y(v), y(0)), height = Math.abs(y(v) - y(0));
                root.appendChild(svg('rect', { x: x0, y: top, width: Math.max(barW - 2, 1), height, class: `ssr-chart__bar ${cls}`, rx: 2 },
                    svg('title', null, `${labels[i]} \u2014 ${s.name}: ${fmt(v)}`)));
            });
        }
    });
    return root;
}

export const chartView = {
    id: 'chart',
    label: 'Chart',

    canRender(section, ctx) {
        const c = section.chart;
        if (!c || !Array.isArray(c.labels) || !c.labels.length || !Array.isArray(c.series) || !c.series.length) return false;
        if (ctx?.options?.chartRenderer) return true;
        return ['bar', 'line'].includes(norm(c.kind));
    },

    render(section, ctx) {
        const { h } = ctx;
        const spec = section.chart;
        const fmt = (v) => ctx.formatValue(v, spec.valueFormat);
        const host = h('figure', { class: 'ssr-chart' });
        if (spec.title) host.appendChild(h('figcaption', { class: 'ssr-chart__title', text: spec.title }));

        const body = h('div', { class: 'ssr-chart__body' });
        host.appendChild(body);
        if (ctx.options.chartRenderer) {
            // Plug in Chart.js / ECharts: chartRenderer(spec, hostElement, ctx) -> optional cleanup fn
            const cleanup = ctx.options.chartRenderer(spec, body, ctx);
            if (typeof cleanup === 'function') ctx.cleanups.push(cleanup);
        } else {
            body.appendChild(drawSvg(spec, ctx, fmt));
        }

        if (spec.series.length > 1) {
            host.appendChild(h('ul', { class: 'ssr-chart__legend' }, spec.series.map((s, i) =>
                h('li', null, h('span', { class: `ssr-chart__swatch ssr-series-${(i % 6) + 1}`, attrs: { 'aria-hidden': 'true' } }), s.name))));
        }

        // The same numbers as a real table, for screen readers
        host.appendChild(h('table', { class: 'ssr-visually-hidden' },
            h('caption', { text: spec.title || ctx.t('chart') }),
            h('thead', null, h('tr', null, h('th', { text: '' }), spec.series.map((s) => h('th', { text: s.name })))),
            h('tbody', null, spec.labels.map((l, i) =>
                h('tr', null, h('th', { text: l }), spec.series.map((s) => h('td', { text: fmt(Number(s.values?.[i]) || 0) })))))));
        return host;
    },
};
