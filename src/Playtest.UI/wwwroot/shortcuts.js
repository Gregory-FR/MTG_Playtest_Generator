// Keyboard shortcuts for the whole window. Typing in a box keeps the box's own undo.
const withCtrl = { a: "add", k: "add", i: "import", s: "save", o: "open", p: "print", y: "redo", z: "undo" };
const alone = { b: "backs", c: "create", "?": "help" };
let handler = null;

// Typing in these boxes replaces what is suggested there.
const select = e => e.target instanceof HTMLInputElement && e.target.matches("[data-select]") && e.target.select();

// Puts what was copied in the list box. Nothing is added until Enter is pressed.
async function paste(app) {
    const box = document.getElementById("add-list");
    if (!box) return;
    let text;
    try {
        text = await navigator.clipboard.readText();
    } catch {
        box.focus();
        app.invokeMethodAsync("OnShortcut", "import-refused");
        return;
    }
    const problem = !text.trim() ? "import-empty" : text.length > box.maxLength ? "import-too-long" : null;
    if (!problem) {
        // Typed in rather than set, so Ctrl+Z in the box brings back what was there.
        box.focus();
        box.select();
        // The browser announces every line on its own, each time with the whole text. Once at the end is enough.
        const hush = e => e.stopImmediatePropagation();
        window.addEventListener("input", hush, true);
        try {
            document.execCommand("insertText", false, text);
        } finally {
            window.removeEventListener("input", hush, true);
        }
        box.dispatchEvent(new InputEvent("input", { bubbles: true }));
        document.getElementById("add-list-now")?.focus();
    }
    app.invokeMethodAsync("OnShortcut", problem ?? "imported");
}

export function start(app) {
    stop();
    handler = e => {
        if (e.altKey) return;
        const key = e.key.toLowerCase();
        const ctrl = e.ctrlKey || e.metaKey;
        if (ctrl && key === "enter") {
            const form = e.target instanceof Element ? e.target.closest(".add-panel form") : null;
            if (!form) return;
            e.preventDefault();
            if (!e.repeat) form.requestSubmit();
            return;
        }
        // These move through the names, so they shouldn't move the cursor in the box too.
        if ((key === "arrowdown" || key === "arrowup") && e.target instanceof Element && e.target.id === "add-card") e.preventDefault();
        let action = (ctrl ? withCtrl : alone)[key];
        if (ctrl && e.shiftKey) action = key === "z" ? "redo" : null;
        if (!action) return;
        const typing = e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement || e.target instanceof HTMLSelectElement;
        if (typing && (!ctrl || key === "a" || action === "undo" || action === "redo")) return;
        e.preventDefault(); // or the browser would open its own print, save or open window
        if (action === "add") { // done here, so no letter typed straight after it is lost
            const box = document.querySelector(".dialog") ? null : document.getElementById("add-card");
            box?.focus();
            box?.select();
            return;
        }
        if (action === "import") {
            if (!e.repeat && !document.querySelector(".dialog")) paste(app);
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
