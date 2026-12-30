// During fast typing the part can appear a moment after this is called.
export function focus(card, selector, tries = 20) {
    const part = card?.querySelector(selector);
    if (part) part.focus();
    else if (card?.isConnected && tries > 0) setTimeout(() => focus(card, selector, tries - 1), 25);
}
