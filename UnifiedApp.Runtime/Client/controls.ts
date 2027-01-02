import $ from "./jquery";
import "kendo-ui-core/esm/kendo.dropdownlist.js";
import "kendo-ui-core/esm/kendo.button.js";

// The grid and each modal own separate sets of widgets.
export class Controls {
    constructor(private readonly root: HTMLElement) {}

    filters(change: () => void) {
        $(this.root).find("select").kendoDropDownList({change});
        $(this.root).find("#new").kendoButton({themeColor: "primary"});
    }

    dispose() {
        kendo.destroy(this.root);
    }
}
