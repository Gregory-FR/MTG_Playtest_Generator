// A button can take itself away or switch itself off when pressed. The focus would then leave the window, and Escape would go nowhere.
export function keepFocus(dialog) {
    if (!dialog) return; // closed already
    const isLost = () => document.activeElement === document.body || document.activeElement?.matches(":disabled");
    new MutationObserver(() => {
        if (isLost() && [...document.querySelectorAll(".dialog")].at(-1) === dialog) dialog.focus({ preventScroll: true });
    }).observe(dialog, { subtree: true, childList: true, attributeFilter: ["disabled"] });
}
