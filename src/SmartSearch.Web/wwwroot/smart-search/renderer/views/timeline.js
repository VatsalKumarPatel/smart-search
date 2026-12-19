import { asItems, fieldType, compareValues, sortKey, visibleIn } from '../model.js';
import { fieldNode, titleNode, badgesNode, linksNode } from './shared.js';

const isDate = (f) => ['date', 'datetime'].includes(fieldType(f));
const timeField = (item) => (item.fields || []).find(isDate);

export const timelineView = {
    id: 'timeline',
    label: 'Timeline',
    canRender: (section) => { const i = asItems(section); return i.length > 0 && i.every((x) => timeField(x)); },

    render(section, ctx) {
        const { h } = ctx;
        // newest first, by the ISO sortValue when the server sends one
        const items = [...asItems(section)].sort((a, b) => compareValues(sortKey(timeField(b)), sortKey(timeField(a))));
        return h('ol', { class: 'ssr-timeline' }, items.map((item) => {
            const tf = timeField(item);
            const rest = (item.fields || []).filter((f) => f !== tf && visibleIn(f, 'timeline'));
            return h('li', { class: 'ssr-timeline__item' },
                h('time', { class: 'ssr-timeline__time', text: tf.value ?? '', attrs: { datetime: tf.sortValue } }),
                h('div', { class: 'ssr-timeline__body' },
                    titleNode(ctx, item),
                    item.subtitle ? h('div', { class: 'ssr-muted ssr-small', text: item.subtitle }) : null,
                    badgesNode(ctx, item.badges),
                    rest.length ? h('dl', { class: 'ssr-fields ssr-fields--inline' }, rest.map((f) =>
                        h('div', { class: 'ssr-fields__row' }, h('dt', { text: f.label }), h('dd', null, fieldNode(ctx, f))))) : null,
                    linksNode(ctx, item)));
        }));
    },
};
