// Adapt an existing IIFE by exposing mount and cleanup instead of running
// document-level initialization on every import.
const taskPanel = (() => ({
    start(root: HTMLElement, patient: string) {
        const caption = document.createElement("p");
        caption.textContent = "Follow-up tasks for " + patient;
        root.prepend(caption);
        return () => caption.remove();
    }
}))();

export function createPage(root: HTMLElement, _context: unknown, patient: string) {
    let stop: (() => void) | undefined;
    return {
        mount() { stop = taskPanel.start(root,patient); },
        dispose() { stop?.(); }
    };
}
