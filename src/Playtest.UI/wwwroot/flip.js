// Turns cards over on the sheet. It only ever draws on top, so the sheet itself is never touched or held up.
const calm = matchMedia("(prefers-reduced-motion: reduce)");
const most = 24; // at once, so a big change stays smooth
const turning = new Map(); // the place on a sheet to how to stop what is turning there
let watcher = null;

export function start() {
    stop();
    watcher = new MutationObserver(changed);
    watcher.observe(document.body, { subtree: true, childList: true, attributeFilter: ["href"], attributeOldValue: true });
}

export function stop() {
    watcher?.disconnect();
    watcher = null;
    for (const end of [...turning.values()]) end();
}

/** All the way round and back to the same picture, for a card that was just chosen. */
export function spin(card) {
    const image = card?.querySelector("image");
    if (image) flip(image, image.getAttribute("href"), image.getAttribute("href"), 0);
}

const place = image => `${image.getAttribute("x")} ${image.getAttribute("y")}`;
const isBack = image => image.closest(".back-side") !== null;

function changed(changes) {
    if (calm.matches) return;
    const before = new Map(), after = new Map(); // by sheet, then by place
    const note = (to, sheet, image, what) => {
        if (!to.has(sheet)) to.set(sheet, new Map());
        if (!to.get(sheet).has(place(image))) to.get(sheet).set(place(image), what);
    };
    const imagesIn = node => !(node instanceof Element) ? [] : node.matches("image") ? [node] : node.querySelectorAll("image");
    for (const change of changes) {
        const sheet = change.target.closest?.(".sheet svg");
        if (!sheet) continue;
        if (change.type === "attributes") {
            if (!change.target.matches("image")) continue;
            note(before, sheet, change.target, { href: change.oldValue, back: isBack(change.target) });
            note(after, sheet, change.target, change.target);
        } else {
            for (const node of change.removedNodes)
                for (const image of imagesIn(node))
                    note(before, sheet, image, { href: image.getAttribute("href"), back: isBack(image) });
            for (const node of change.addedNodes)
                for (const image of imagesIn(node))
                    note(after, sheet, image, image);
        }
    }
    let order = 0;
    for (const [sheet, images] of after) {
        for (const [where, image] of images) {
            const old = before.get(sheet)?.get(where), href = image.getAttribute("href");
            if (!image.isConnected || old?.href === href) continue;
            if (isBack(image) && !old) continue; // the back itself just arrived
            if (flip(image, old?.href ?? null, href, order * 25, old ? old.back !== isBack(image) : true)) order++;
        }
    }
}

/**
 * @param from What the card showed, or null if it had no picture, which then turns up from its back.
 * @param isHalf Turns over once, from one picture to the other. Otherwise the card's back is seen on the way round.
 */
function flip(image, from, to, delay, isHalf = false) {
    const sheet = image.closest("svg"), scroller = image.closest(".sheets");
    const back = document.getElementById("card-back")?.src;
    if (calm.matches || !sheet || !scroller || !back || (from === null && isBack(image))) return false;
    from ??= back;

    // Only the part up to the cut line turns, with its round corners.
    const box = image.getBoundingClientRect(), room = scroller.getBoundingClientRect();
    if (box.bottom < room.top || box.top > room.bottom || box.right < room.left || box.left > room.right) return false;
    const key = `${[...scroller.querySelectorAll("svg")].indexOf(sheet)} ${place(image)}`;
    turning.get(key)?.();
    if (turning.size >= most) return false;
    const mm = box.width / Number(image.getAttribute("width"));
    const trim = Number(sheet.dataset.bleed) * mm;

    const make = (name, parent) => {
        const made = document.createElement("div");
        made.className = name;
        parent.append(made);
        return made;
    };
    const stage = make("flip-stage", document.body);
    Object.assign(stage.style, { left: `${room.left}px`, top: `${room.top}px`, width: `${scroller.clientWidth}px`, height: `${scroller.clientHeight}px` });
    const spot = make("flip-spot", stage);
    Object.assign(spot.style, {
        left: `${box.left - room.left + trim}px`, top: `${box.top - room.top + trim}px`,
        width: `${box.width - 2 * trim}px`, height: `${box.height - 2 * trim}px`,
    });
    const card = make("flip-card", spot);
    const side = (name, href) => {
        const made = make(`flip-side ${name}`, card);
        made.style.borderRadius = `${Number(sheet.dataset.corner) * mm}px`;
        const picture = document.createElement("img");
        picture.src = href;
        Object.assign(picture.style, { left: `${-trim}px`, top: `${-trim}px`, width: `${box.width}px`, height: `${box.height}px` });
        made.append(picture);
        return picture;
    };
    const front = side("front", from);
    side("behind", isHalf ? to : back);

    const time = isHalf ? 380 : 560, whole = isHalf ? 180 : 360;
    const turn = card.animate([
        { transform: "rotateY(0) scale(1)" },
        { transform: `rotateY(${whole / 2}deg) scale(1.07)` },
        { transform: `rotateY(${whole}deg) scale(1)` },
    ], { duration: time, delay, easing: "cubic-bezier(.35, .1, .25, 1)", fill: "both" });
    const swap = isHalf ? 0 : setTimeout(() => { front.src = to; }, delay + time / 2); // while the back is showing
    image.style.visibility = "hidden";

    const end = () => {
        if (turning.get(key) !== end) return;
        turning.delete(key);
        clearTimeout(swap);
        scroller.removeEventListener("scroll", end);
        turn.cancel();
        image.style.visibility = "";
        stage.remove();
    };
    turning.set(key, end);
    scroller.addEventListener("scroll", end, { once: true, passive: true });
    turn.onfinish = end;
    return true;
}
