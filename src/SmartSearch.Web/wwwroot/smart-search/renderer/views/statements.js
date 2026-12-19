import { asItems, norm } from '../model.js';

export const statementsView = {
    id: 'statements',
    label: 'Sentences',
    canRender: (section) => asItems(section).some((i) => (i.statement || []).length > 0),

    render(section, ctx) {
        const { h } = ctx;
        return h('ul', { class: 'ssr-statements' }, asItems(section)
            .filter((i) => (i.statement || []).length > 0)
            .map((item) => h('li', null, item.statement.map((seg) => {
                if (seg.link) return ctx.link(seg.link, seg.text, item);
                const style = norm(seg.style);
                if (style === 'strong') return h('strong', { text: seg.text });
                if (style === 'muted') return h('span', { class: 'ssr-muted', text: seg.text });
                return seg.text;
            }))));
    },
};
