export function startDrag(art, pointer) {
    try { art.setPointerCapture(pointer); } catch { /* the button was already let go */ }
    return art.getBoundingClientRect().width;
}
