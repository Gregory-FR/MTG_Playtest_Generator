export function attach(info) {
    const [button, box] = info.children, gap = 8;
    box.addEventListener("beforetoggle", e => {
        if (e.newState !== "open") return;
        const at = button.getBoundingClientRect();
        box.style.setProperty("--top", `${at.bottom + gap}px`);
        box.style.setProperty("--right", `${Math.max(gap, document.documentElement.clientWidth - at.right)}px`);
    });
    // A button in it leads elsewhere.
    box.addEventListener("click", e => {
        if (e.target.closest("button")) box.hidePopover();
    });
    // Escape closes the box alone, not the window it is in.
    info.addEventListener("keydown", e => {
        if (e.key === "Escape" && box.matches(":popover-open")) e.stopPropagation();
    });
}
