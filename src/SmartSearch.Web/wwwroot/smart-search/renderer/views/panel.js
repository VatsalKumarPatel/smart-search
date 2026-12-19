import { asItems, visibleIn } from '../model.js';
import { fieldNode, titleNode, badgesNode, linksNode } from './shared.js';

export const panelView = {
    id: 'panel',
    label: 'Details',
    canRender: (section) => asItems(section).length > 0,

    render(section, ctx) {
        const { h } = ctx;
        return h('div', { class: 'ssr-panels' }, asItems(section).map((item) => {
            const fields = (item.fields || []).filter((f) => visibleIn(f, 'panel'));
            return h('article', { class: 'ssr-panel' },
                h('header', { class: 'ssr-panel__head' },
                    item.initials ? h('span', { class: 'ssr-avatar ssr-avatar--lg', text: item.initials, attrs: { 'aria-hidden': 'true' } }) : null,
                    h('div', null,
                        titleNode(ctx, item, 'ssr-panel__title'),
                        item.subtitle ? h('div', { class: 'ssr-muted', text: item.subtitle }) : null,
                        badgesNode(ctx, item.badges))),
                h('dl', { class: 'ssr-fields ssr-fields--wide' }, fields.map((f) =>
                    h('div', { class: 'ssr-fields__row' }, h('dt', { text: f.label }), h('dd', null, fieldNode(ctx, f))))),
                linksNode(ctx, item) ? h('footer', { class: 'ssr-panel__foot' }, linksNode(ctx, item)) : null);
        }));
    },
};
