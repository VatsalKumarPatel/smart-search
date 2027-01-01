export interface GridOptions {
    title: string;
    single: string;
    name: string;
    detail: string;
    statuses: string[];
}

export interface Page {
    mount(): void;
    dispose(): void;
}

export interface Platform {
    createGrid(options: GridOptions): Page;
}
