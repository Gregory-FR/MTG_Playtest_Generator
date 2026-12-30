// Gives the place and width of the card on the screen.
export function startDrag(held, pointer) {
    try { held.setPointerCapture(pointer); } catch { /* the button was already let go */ }
    const card = held.closest(".cc-table").getBoundingClientRect();
    return [card.left, card.top, card.width];
}

// A stroke is drawn here while it is made, as asking the app at every movement would lag. The app only gets the finished one.
export function paint(board, app) {
    const line = board.querySelector(".cc-stroke"), ring = board.querySelector(".cc-ring");
    const longest = 1500;
    let points = null, apart = 0;

    const at = e => {
        const card = board.getBoundingClientRect(), mm = 63 / card.width;
        return [(e.clientX - card.left) * mm, (e.clientY - card.top) * mm].map(n => Math.round(n * 100) / 100);
    };
    const add = ([x, y]) => {
        if (points.length && Math.hypot(x - points.at(-2), y - points.at(-1)) < apart) return;
        points.push(x, y);
        if (points.length < longest * 2) return;
        points = points.filter((_, i) => i % 4 < 2);
        apart *= 2;
    };
    const show = () => line.setAttribute("d", `M${points[0]} ${points[1]}L${points.join(" ")}`);

    board.addEventListener("pointerdown", e => {
        if (e.button !== 0 || points) return;
        try { board.setPointerCapture(e.pointerId); } catch { /* the button was already let go */ }
        [points, apart] = [[], .15];
        add(at(e));
        show();
    });
    board.addEventListener("pointermove", e => {
        const [x, y] = at(e);
        ring.setAttribute("transform", `translate(${x} ${y})`);
        if (!points) return;
        const moves = e.getCoalescedEvents?.() ?? [];
        for (const move of moves.length ? moves : [e]) add(at(move));
        show();
    });
    const end = async () => {
        if (!points) return;
        const done = points;
        points = null;
        try { await app.invokeMethodAsync("Painted", done); } catch { /* the window was closed */ }
        if (!points) line.setAttribute("d", "");
    };
    board.addEventListener("pointerup", end);
    board.addEventListener("pointercancel", end);
}
