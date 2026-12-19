import { asItems, visibleIn } from '../model.js';
import { fieldNode, titleNode, badgesNode, linksNode } from './shared.js';

export const cardsView = {
    id: 'cards',
    label: 'Cards',
    canRender: (section) => asItems(section).length > 0,

    render(section, ctx) {
        const { h } = ctx;
        return h('div', { class: 'ssr-cards' }, asItems(section).map((item) => {
            const fields = (item.fields || []).filter((f) => visibleIn(f, 'cards'));
            return h('article', { class: 'ssr-card' },
                h('header', { class: 'ssr-card__head' },
                    item.initials ? h('span', { class: 'ssr-avatar', text: item.initials, attrs: { 'aria-hidden': 'true' } }) : null,
                    h('div', null,
                        titleNode(ctx, item, 'ssr-card__title'),
                        item.subtitle ? h('div', { class: 'ssr-muted ssr-small', text: item.subtitle }) : null)),
                badgesNode(ctx, item.badges),
                fields.length
                    ? h('dl', { class: 'ssr-fields' }, fields.map((f) =>
                        h('div', { class: 'ssr-fields__row' }, h('dt', { text: f.label }), h('dd', null, fieldNode(ctx, f)))))
                    : null,
                linksNode(ctx, item) ? h('footer', { class: 'ssr-card__foot' }, linksNode(ctx, item)) : null);
        }));
    },
};
