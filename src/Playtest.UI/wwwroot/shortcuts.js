// Keyboard shortcuts for the whole window. Typing in a box keeps the box's own undo.
const withCtrl = { k: "add", s: "save", o: "open", p: "print", y: "redo", z: "undo" };
const alone = { b: "backs", c: "create", "?": "help" };
let handler = null;

// Typing in these boxes replaces what is suggested there.
const select = e => e.target instanceof HTMLInputElement && e.target.matches("[data-select]") && e.target.select();

export function start(app) {
    stop();
    handler = e => {
        if (e.altKey) return;
        const key = e.key.toLowerCase();
        const ctrl = e.ctrlKey || e.metaKey;
        let action = (ctrl ? withCtrl : alone)[key];
        if (ctrl && e.shiftKey) action = key === "z" ? "redo" : null;
        if (!action) return;
        const typing = e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement || e.target instanceof HTMLSelectElement;
        if (typing && (!ctrl || action === "undo" || action === "redo")) return;
        e.preventDefault(); // or the browser would open its own print, save or open window
        if (action === "add") { // done here, so no letter typed straight after it is lost
            const box = document.querySelector(".dialog") ? null : document.getElementById("add-card");
            box?.focus();
            box?.select();
            return;
        }
        if (!e.repeat) app.invokeMethodAsync("OnShortcut", action);
    };
    document.addEventListener("keydown", handler);
    document.addEventListener("focusin", select);
}

export function stop() {
    if (handler) document.removeEventListener("keydown", handler);
    document.removeEventListener("focusin", select);
    handler = null;
}
