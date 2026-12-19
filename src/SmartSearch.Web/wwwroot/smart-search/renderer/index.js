// Smart Search renderer: turns a SmartSearchResponse (JSON) into DOM.
// No framework, no build step, no innerHTML. See README.md.

import { createDom, safeUrl } from './dom.js';
import { layoutId, norm } from './model.js';
import { listView } from './views/list.js';
import { cardsView } from './views/cards.js';
import { panelView } from './views/panel.js';
import { statementsView } from './views/statements.js';
import { timelineView } from './views/timeline.js';
import { kpiView } from './views/kpi.js';
import { chartView } from './views/chart.js';

export { safeUrl };

const DEFAULT_LABELS = {
    name: 'Name', actions: 'Actions', chart: 'Chart', noResults: 'No results found.',
    showing: 'Showing', of: 'of', view: 'View', previous: 'Previous', next: 'Next', page: 'Page',
    didYouMean: 'Did you mean', couldNotShow: 'This result could not be displayed.',
    refine: 'Refine your search', refineChoose: 'Choose one to continue',
};

export const builtInViews = [listView, cardsView, panelView, statementsView, timelineView, kpiView, chartView];

/**
 * createRenderer(container, options)
 *   options.origin        origin used to allow absolute links (default: page origin)
 *   options.locale        for number formatting (default: browser)
 *   options.currency      ISO code used when a chart valueFormat is "currency" (default USD)
 *   options.layoutChange  'local' (default): switch view in the browser using the data already loaded
 *                         'server': only raise the "layoutchange" event and let the host re-fetch
 *   options.views         extra/override views: [{ id, label, canRender(section, ctx), render(section, ctx) }]
 *   options.chartRenderer (spec, hostElement, ctx) => cleanup?   use Chart.js / ECharts instead of built-in SVG
 *   options.labels        override UI text (translations)
 */
export function createRenderer(container, options = {}) {
    const doc = container.ownerDocument;
    const { h, svg } = createDom(doc);
    const labels = { ...DEFAULT_LABELS, ...(options.labels || {}) };
    const origin = options.origin ?? doc.defaultView?.location?.origin;
    const registry = new Map();
    for (const v of [...builtInViews, ...(options.views || [])]) registry.set(layoutId(v.id), v);

    const listeners = new Map();
    const on = (evt, fn) => {
        if (!listeners.has(evt)) listeners.set(evt, new Set());
        listeners.get(evt).add(fn);
        return () => listeners.get(evt)?.delete(fn);
    };
    const emit = (evt, detail) => (listeners.get(evt) ? [...listeners.get(evt)].forEach((fn) => fn(detail)) : undefined);

    const numberFmt = (opts) => new Intl.NumberFormat(options.locale, opts);
    const ctx = {
        h, svg, doc, options, cleanups: [],
        t: (k) => labels[k] ?? k,
        formatValue(v, format) {
            const n = Number(v);
            if (!Number.isFinite(n)) return String(v);
            if (norm(format) === 'currency') {
                return numberFmt({ style: 'currency', currency: options.currency || 'USD', maximumFractionDigits: 0 }).format(n);
            }
            return numberFmt({ maximumFractionDigits: 2 }).format(n);
        },
        /** Anchor for a ResultLink. Disallowed URLs are shown as plain text. */
        link(link, text, item) {
            const url = safeUrl(link?.url, origin);
            const label = text ?? link?.label ?? '';
            if (!url) return h('span', { text: label });
            return h('a', {
                class: 'ssr-link', text: label,
                attrs: { href: url, 'data-ssr-link': link.key },
                on: { click: () => emit('linkclick', { link, item }) },
            });
        },
    };

    let response = null;
    const overrides = new Map();   // section index -> chosen layout (local mode)

    // ---------------------------------------------------------------- layout choice
    const viewFor = (id) => registry.get(layoutId(id));
    const canRender = (id, section) => {
        const v = viewFor(id);
        if (!v) return false;
        try { return v.canRender(section, ctx); } catch { return false; }
    };

    function choose(section, idx) {
        const wanted = [overrides.get(idx), section.layout, ...(section.availableLayouts || []), 'list']
            .filter(Boolean).map(layoutId);
        return wanted.find((id) => id !== 'empty' && canRender(id, section)) ?? null;
    }

    function toggleLayouts(section) {
        const ids = [...new Set([section.layout, ...(section.availableLayouts || [])].filter(Boolean).map(layoutId))];
        return ids.filter((id) => id !== 'empty' && canRender(id, section));
    }

    // ---------------------------------------------------------------- pieces
    const messageNode = (m) =>
        h('div', { class: `ssr-message ssr-message--${norm(m.kind) || 'info'}`, attrs: { role: norm(m.kind) === 'error' ? 'alert' : 'status' }, text: m.text });

    function headerNode(r, shown) {
        const bits = [];
        if (r.interpretedAs) bits.push(h('p', { class: 'ssr-interpreted', text: r.interpretedAs }));
        if (shown != null && (r.totalCount > shown || r.hasMore)) {
            bits.push(h('p', { class: 'ssr-muted ssr-small', text: `${labels.showing} ${shown} ${labels.of} ${r.totalCount}${r.hasMore ? '+' : ''}` }));
        }
        if ((r.notes || []).length) bits.push(h('ul', { class: 'ssr-notes' }, r.notes.map((n) => h('li', { text: n }))));
        return bits.length ? h('header', { class: 'ssr-header' }, bits) : null;
    }

    function toggleNode(section, idx, current) {
        const ids = toggleLayouts(section);
        if (ids.length < 2) return null;
        return h('div', { class: 'ssr-toggle', attrs: { role: 'group', 'aria-label': labels.view } }, ids.map((id) =>
            h('button', {
                class: 'ssr-toggle__btn', text: viewFor(id).label, attrs: { type: 'button', 'aria-pressed': String(id === current) },
                on: { click: () => switchLayout(section, idx, id) },
            })));
    }

    /**
     * Too many matches ("transactions for john" matched 12 clients): the message plus a few matches to choose from.
     * Choosing one raises "refine" with the option. Host: option.pick -> re-run the stored query pinned to it
     * (no LLM call); otherwise run option.prompt as a new search.
     */
    function refineNode(refine, section) {
        const options = Array.isArray(refine.options) ? refine.options : [];
        const total = Number(refine.totalMatches) || options.length;
        const hint = options.length
            ? `${labels.refineChoose}${total > options.length ? ` (${labels.showing} ${options.length} ${labels.of} ${total})` : ''}`
            : null;
        return h('div', { class: 'ssr-refine', attrs: { role: 'region', 'aria-label': labels.refine } },
            h('p', { class: 'ssr-refine__message', text: refine.message }),
            hint ? h('p', { class: 'ssr-muted ssr-small', text: hint }) : null,
            options.length
                ? h('ul', { class: 'ssr-refine__list' }, options.map((o) => h('li', null,
                    h('button', {
                        class: 'ssr-refine__option', attrs: { type: 'button' },
                        on: { click: () => emit('refine', { option: o, section }) },
                    },
                    h('span', { class: 'ssr-refine__label', text: o.label }),
                    o.detail ? h('span', { class: 'ssr-muted ssr-small ssr-refine__detail', text: o.detail }) : null))))
                : null);
    }

    function bodyNode(section, idx) {
        if (section.refine) return refineNode(section.refine, section);
        if (section.message) return messageNode(section.message);
        const id = choose(section, idx);
        if (!id) return h('p', { class: 'ssr-empty', text: labels.noResults });
        let content;
        try {
            content = viewFor(id).render(section, ctx);
        } catch (err) {
            console.error('[smart-search] view failed', id, err);
            content = messageNode({ kind: 'error', text: labels.couldNotShow });
        }
        return h('div', { class: 'ssr-body', attrs: { 'data-ssr-layout': id } }, toggleNode(section, idx, id), content);
    }

    function sectionNode(section, idx, titled) {
        const wrap = h('section', { class: 'ssr-section', attrs: { 'data-ssr-section': idx } });
        if (titled && section.sectionTitle) wrap.appendChild(h('h3', { class: 'ssr-section__title', text: section.sectionTitle }));
        const hdr = titled ? headerNode(section, (section.items || []).length) : null;
        if (hdr) wrap.appendChild(hdr);
        wrap.appendChild(bodyNode(section, idx));
        return wrap;
    }

    function switchLayout(section, idx, id) {
        emit('layoutchange', { sectionIndex: idx, layout: id, section });
        if (options.layoutChange === 'server') return;
        overrides.set(idx, id);
        const old = container.querySelector(`[data-ssr-section="${idx}"] > .ssr-body`);
        if (old) old.replaceWith(bodyNode(section, idx));
    }

    function pagingNode(p) {
        if (!p || !(p.totalPages > 1)) return null;
        const btn = (text, page, disabled) => h('button', {
            class: 'ssr-btn', text, attrs: { type: 'button', disabled }, on: { click: () => emit('page', { page }) },
        });
        return h('nav', { class: 'ssr-paging', attrs: { 'aria-label': 'Pagination' } },
            btn(labels.previous, p.page - 1, p.page <= 1),
            h('span', { class: 'ssr-muted', text: `${labels.page} ${p.page} ${labels.of} ${p.totalPages}` }),
            btn(labels.next, p.page + 1, p.page >= p.totalPages));
    }

    function didYouMeanNode(nr) {
        if (!nr || norm(nr.status) !== 'suggest' || !(nr.suggestions || []).length) return null;
        return h('div', { class: 'ssr-dym' },
            h('p', { text: `${labels.didYouMean} \u201C${nr.input}\u201D?` }),
            h('ul', null, nr.suggestions.map((s) => h('li', null,
                h('button', { class: 'ssr-btn', text: s.displayName, attrs: { type: 'button' }, on: { click: () => emit('suggestion', { suggestion: s }) } }),
                s.detail ? h('span', { class: 'ssr-muted ssr-small', text: ` ${s.detail}` }) : null))));
    }

    function followUpsNode(list) {
        if (!(list || []).length) return null;
        return h('div', { class: 'ssr-followups' }, list.map((f) =>
            h('button', { class: 'ssr-chip', text: f.text, attrs: { type: 'button' }, on: { click: () => emit('followup', { followUp: f }) } })));
    }

    // ---------------------------------------------------------------- public API
    function runCleanups() { ctx.cleanups.splice(0).forEach((fn) => { try { fn(); } catch { /* ignore */ } }); }

    function render(r) {
        runCleanups();
        response = r;
        overrides.clear();
        container.textContent = '';
        const sections = Array.isArray(r.sections) ? r.sections : [];
        let parts;
        if (r.message && !r.refine && !sections.length) {
            parts = [messageNode(r.message)];
        } else if (sections.length) {
            parts = [headerNode(r, null), ...sections.map((s, i) => sectionNode(s, i, true))];
        } else {
            parts = [headerNode(r, (r.items || []).length), didYouMeanNode(r.nameResolution), sectionNode(r, 0, false)];
        }
        const root = h('div', { class: 'ssr-root' }, ...parts, pagingNode(r.paging), followUpsNode(r.followUps));
        container.appendChild(root);
        emit('render', { response: r });
    }

    function destroy() {
        runCleanups();
        container.textContent = '';
        listeners.clear();
        response = null;
    }

    return {
        render, destroy, on,
        registerView: (v) => registry.set(layoutId(v.id), v),
        setLayout(sectionIndex, id) {
            const sections = response?.sections?.length ? response.sections : response ? [response] : [];
            const s = sections[sectionIndex];
            if (s) switchLayout(s, sectionIndex, layoutId(id));
        },
    };
}
