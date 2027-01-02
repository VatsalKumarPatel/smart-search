import type { Page, PageContext } from "../contracts";

export abstract class BaseComponent implements Page {
    protected readonly life = new AbortController();
    constructor(protected root: HTMLElement) {}
    abstract mount(): void;
    dispose() { this.life.abort(); }
}

export abstract class BasePage extends BaseComponent {
    constructor(root: HTMLElement, protected context: PageContext, protected patient: string) {
        super(root);
    }
}
