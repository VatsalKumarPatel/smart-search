import jquery from "jquery";

// Core's ESM modules expect jQuery on window before they register widgets.
Object.assign(window, { jQuery: jquery, $: jquery });
export default jquery;
