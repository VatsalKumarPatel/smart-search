import { BasePage } from "../../Client/runtime/BasePage";
import type { PageContext } from "../../Client/contracts";

class RecordsPage extends BasePage {
    mount() {
        const summary = document.createElement("details");
        const title = document.createElement("summary");
        title.textContent = "Patient " + this.patient + " · Record requirements";
        const description = document.createElement("p");
        description.textContent = this.context.fields.filter(f => f.required).map(f => f.label).join(", ")
            || "No additional fields required.";
        summary.append(title,description);
        this.root.querySelector("[data-crud-slot]")!.before(summary);
    }
}

export function createPage(root: HTMLElement, context: PageContext, patient: string) {
    return new RecordsPage(root,context,patient);
}
