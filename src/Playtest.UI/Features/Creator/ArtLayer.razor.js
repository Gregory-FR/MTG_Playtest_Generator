// Gives the place and width of the card on the screen.
export function startDrag(held, pointer) {
    try { held.setPointerCapture(pointer); } catch { /* the button was already let go */ }
    const card = held.closest(".cc-table").getBoundingClientRect();
    return [card.left, card.top, card.width];
}
