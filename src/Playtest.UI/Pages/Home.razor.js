const withCtrl = { a: "add", k: "add", i: "import", s: "save", o: "open", p: "print", y: "redo", z: "undo" };
const alone = { b: "backs", c: "create", "?": "help" };
let listening = null;

// Typing then replaces what is suggested there.
const select = e => e.target instanceof HTMLInputElement && e.target.matches("[data-select]") && e.target.select();

// Nothing is added until Enter is pressed.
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
        // Typed in, so Ctrl+Z in the box brings back what was there.
        box.focus();
        box.select();
        // The browser announces every line with the whole text. Once at the end is enough.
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
    listening = new AbortController();
    const { signal } = listening;
    document.addEventListener("keydown", e => {
        if (e.altKey) return;
        const key = e.key.toLowerCase();
        const ctrl = e.ctrlKey || e.metaKey;
        if (ctrl && key === "enter") {
            const form = e.target instanceof Element && e.target.matches("input, textarea, .add-panel *") ? e.target.closest("form") : null;
            if (!form) return;
            e.preventDefault();
            if (!e.repeat && !form.querySelector("[type=submit]:disabled")) form.requestSubmit();
            return;
        }
        // Or the cursor in the box would move too.
        if ((key === "arrowdown" || key === "arrowup") && e.target instanceof Element && e.target.id === "add-card") e.preventDefault();
        let action = (ctrl ? withCtrl : alone)[key];
        if (ctrl && e.shiftKey) action = key === "z" ? "redo" : null;
        if (!action) return;
        const typing = e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement || e.target instanceof HTMLSelectElement;
        if (typing && (!ctrl || key === "a" || action === "undo" || action === "redo")) return; // the box has its own undo
        e.preventDefault(); // or the browser would open its own window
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
    }, { signal });
    document.addEventListener("focusin", select, { signal });
}

export function stop() {
    listening?.abort();
}
