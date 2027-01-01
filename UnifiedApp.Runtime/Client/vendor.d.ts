declare module "kendo-ui-core/esm/*.js";
// Core 2026.4 refers to this type unqualified in two global declarations.
type IconDescriptor = kendo.ui.IconDescriptor;

declare module "*.html" {
    const html: string;
    export default html;
}

declare module "*.cshtml" {
    const html: string;
    export default html;
}
