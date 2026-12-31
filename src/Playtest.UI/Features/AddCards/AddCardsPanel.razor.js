// Blazor can't scroll. The marked name is the one the box says is active.
export function showMarked(input) {
    document.getElementById(input?.getAttribute("aria-activedescendant"))?.scrollIntoView({ block: "nearest" });
}
