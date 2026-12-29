// During fast typing the part can appear a moment after this is called.
export function focus(card, selector, tries = 20) {
    const part = card?.querySelector(selector);
    if (part) part.focus();
    else if (card?.isConnected && tries > 0) setTimeout(() => focus(card, selector, tries - 1), 25);
}

export function insert(editor, text) {
    if (!editor) return;
    const active = editor.contains(document.activeElement) ? document.activeElement : null;
    const field = active ?? editor.querySelector("textarea, input");
    if (!field) return;
    if (!active) {
        field.focus();
        field.setSelectionRange(field.value.length, field.value.length);
    }
    field.setRangeText(text, field.selectionStart, field.selectionEnd, "end");
    field.dispatchEvent(new Event("input", { bubbles: true }));
}

export function startDrag(art, card, pointer) {
    try { art.setPointerCapture(pointer); } catch { /* the button was already let go */ }
    return card.getBoundingClientRect().width;
}
