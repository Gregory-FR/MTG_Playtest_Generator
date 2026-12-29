// Tells the gallery which tiles are in or near view, so only their pictures are fetched and kept.
let watcher = null, timer = 0, shown = null;

export function watch(grid, gallery) {
    stop();
    const inView = new Set();
    watcher = new IntersectionObserver(changes => {
        for (const { target, isIntersecting } of changes)
            isIntersecting ? inView.add(target.dataset.art) : inView.delete(target.dataset.art);
        clearTimeout(timer);
        timer = setTimeout(() => gallery.invokeMethodAsync("OnVisible", [...inView]), 60);
    }, { root: grid, rootMargin: "300px" });
    for (const tile of grid.querySelectorAll("[data-art]"))
        watcher.observe(tile);

    // Start at the current choice, once.
    const chosen = grid.querySelector(".chosen");
    if (chosen && shown !== grid) {
        shown = grid;
        chosen.scrollIntoView({ block: "center" });
    }
}

export function focusTile(grid, id) {
    grid.querySelector(`[data-art="${CSS.escape(id)}"]`)?.focus();
}

export function stop() {
    clearTimeout(timer);
    watcher?.disconnect();
    watcher = null;
}
