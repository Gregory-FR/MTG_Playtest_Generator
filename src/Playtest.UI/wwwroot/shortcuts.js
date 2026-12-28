// Keyboard shortcuts for the whole window. Typing in a box keeps the box's own undo.
let handler = null;

export function start(app) {
    stop();
    handler = e => {
        if (!(e.ctrlKey || e.metaKey) || e.altKey) return;
        const key = e.key.toLowerCase();
        const action = key === "s" ? "save"
            : key === "y" || (key === "z" && e.shiftKey) ? "redo"
            : key === "z" ? "undo"
            : null;
        if (!action) return;
        const typing = e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement;
        if (typing && action !== "save") return;
        e.preventDefault();
        if (!e.repeat) app.invokeMethodAsync("OnShortcut", action);
    };
    document.addEventListener("keydown", handler);
}

export function stop() {
    if (handler) document.removeEventListener("keydown", handler);
    handler = null;
}
