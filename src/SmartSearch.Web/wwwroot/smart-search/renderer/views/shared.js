import { fieldType, toneClass } from '../model.js';

/** One field value as a DOM node. Values arrive already formatted for display. */
export function fieldNode(ctx, field) {
    const { h } = ctx;
    const v = field?.value;
    if (v == null || v === '') return h('span', { class: 'ssr-muted', text: '\u2014' });
    const t = fieldType(field);
    if (t === 'badge') return h('span', { class: 'ssr-badge ssr-badge--neutral', text: v });
    if (t === 'number') return h('span', { class: 'ssr-num', text: v });
    return h('span', { text: v });
}

export function badgesNode(ctx, badges) {
    if (!badges || !badges.length) return null;
    const { h } = ctx;
    return h('span', { class: 'ssr-badges' },
        badges.map((b) => h('span', { class: `ssr-badge ssr-badge--${toneClass(b.tone)}`, text: b.text })));
}

/** Secondary links as a small list of anchors. */
export function linksNode(ctx, item) {
    const links = [item.primaryLink, ...(item.secondaryLinks || [])].filter(Boolean);
    if (!links.length) return null;
    const { h } = ctx;
    return h('span', { class: 'ssr-links' }, links.map((l) => ctx.link(l, l.label, item)));
}

/** Title as a link when the item has a primary link, otherwise plain text. */
export function titleNode(ctx, item, cls = 'ssr-title') {
    const { h } = ctx;
    const inner = item.primaryLink ? ctx.link(item.primaryLink, item.title, item) : h('span', { text: item.title });
    return h('span', { class: cls }, inner);
}
