import $ from "./jquery";
import "kendo-ui-core/esm/kendo.dropdownlist.js";
import "kendo-ui-core/esm/kendo.textbox.js";
import "kendo-ui-core/esm/kendo.numerictextbox.js";
import "kendo-ui-core/esm/kendo.button.js";

// The grid and each modal own separate sets of widgets.
export class Controls {
    constructor(private readonly root: HTMLElement) {}

    filters(change: () => void) {
        $(this.root).find("select").kendoDropDownList({change});
        $(this.root).find("#new").kendoButton({themeColor: "primary"});
    }

    editor(money: boolean) {
        const form = $(this.root);
        form.find("[name=name]").kendoTextBox();
        form.find("select[name=status]").kendoDropDownList({popup: {appendTo: "dialog form"}});
        const detail = form.find("[name=detail]");
        if (money) {
            detail.kendoNumericTextBox({min: 0.01, max: 999999999, decimals: 2, format: "n2"});
        } else {
            detail.kendoTextBox();
        }
    }

    dispose() {
        kendo.destroy(this.root);
    }
}
