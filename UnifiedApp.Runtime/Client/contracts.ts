export interface GridOptions {
    key: string;
    money: boolean;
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


export interface Field {
    code: string;
    label: string;
    kind: "text" | "select" | "date";
    visible: boolean;
    required: boolean;
    order: number;
    maxLength: number;
    choices: string[];
}

export interface Access {
    view: boolean;
    create: boolean;
    edit: boolean;
    delete: boolean;
    detail: "hidden" | "read" | "write";
}

export interface PageContext {
    page: GridOptions;
    fields: Field[];
    version: number;
    access: Access;
    pageSize: number;
    displayKey: string;
    compact: boolean;
    striped: boolean;
}
