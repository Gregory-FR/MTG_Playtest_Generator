// The few things the card creator can't do from C#.

// Puts the keyboard on part of the card. During fast typing the part can appear a moment later than this is called.
export function focus(card, selector, tries = 20) {
    const part = card?.querySelector(selector);
    if (part) part.focus();
    else if (card?.isConnected && tries > 0) setTimeout(() => focus(card, selector, tries - 1), 25);
}

// Types a symbol at the cursor, or at the end if nothing in the box is being typed in.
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

// Keeps following the pointer outside the art, and says how wide the card is on screen.
export function startDrag(art, card, pointer) {
    try { art.setPointerCapture(pointer); } catch { /* the button was already let go */ }
    return card.getBoundingClientRect().width;
}
