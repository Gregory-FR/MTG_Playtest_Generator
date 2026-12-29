// A pressed button that goes away or is switched off drops the focus, and Escape would then go nowhere.
export function keepFocus(dialog) {
    if (!dialog) return; // closed already
    const isLost = () => document.activeElement === document.body || document.activeElement?.matches(":disabled");
    new MutationObserver(() => {
        if (isLost() && [...document.querySelectorAll(".dialog")].at(-1) === dialog) dialog.focus({ preventScroll: true });
    }).observe(dialog, { subtree: true, childList: true, attributeFilter: ["disabled"] });
}
