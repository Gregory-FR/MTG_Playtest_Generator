// Opens the art popup when the pointer rests on a card, and keeps it inside the window.
import * as flip from "./flip.js";

const pauseToOpen = 350, pauseToClose = 250, gap = 14, edge = 8;

let app = null, popup = null, resized = null;
let openCard = null, pendingCard = null, openTimer = 0, closeTimer = 0;
let pointer = { x: 0, y: 0 };
let usedByFocus = false;
let ignoreUntilMoved = false; // a window just closed over a card the pointer happens to be on
let pinned = false; // opened by keyboard, so a pointer lying elsewhere must not close it

const cardAt = target => target instanceof Element ? target.closest("[data-card]") : null;
const cardElement = id => document.querySelector(`[data-card="${CSS.escape(id)}"]`);

export function start(owner) {
    stop();
    app = owner;
    document.addEventListener("pointerover", over);
    document.addEventListener("pointermove", move, { passive: true });
    document.addEventListener("pointerdown", down);
    document.addEventListener("pointerleave", away);
    document.addEventListener("keydown", key);
    document.addEventListener("contextmenu", menu);
    document.addEventListener("dragover", drag);
    document.addEventListener("dragleave", drag);
    document.addEventListener("drop", drop);
    window.addEventListener("resize", keepInside);
    flip.start();
}

export function stop() {
    document.removeEventListener("pointerover", over);
    document.removeEventListener("pointermove", move);
    document.removeEventListener("pointerdown", down);
    document.removeEventListener("pointerleave", away);
    document.removeEventListener("keydown", key);
    document.removeEventListener("contextmenu", menu);
    document.removeEventListener("dragover", drag);
    document.removeEventListener("dragleave", drag);
    document.removeEventListener("drop", drop);
    window.removeEventListener("resize", keepInside);
    clearTimeout(openTimer);
    flip.stop();
    forget();
    app = null;
}

// Called once the popup has been drawn. It then stays where it is put.
export function show(element, cardId, x, y, byKeyboard) {
    forget();
    popup = element;
    openCard = cardId;
    pinned = byKeyboard;
    let left = x + gap, top = y - element.offsetHeight / 3;
    if (left + element.offsetWidth > window.innerWidth - edge)
        left = x - gap - element.offsetWidth;
    place(left, top);
    element.style.visibility = "visible";
    resized = new ResizeObserver(keepInside);
    resized.observe(element);
    element.addEventListener("focusin", () => { usedByFocus = true; });
    if (byKeyboard) element.focus({ preventScroll: true });
}

// Called after the popup has been removed. The focus goes back to the card if the popup had it.
export function hide(cardId, mayFocus) {
    const hadFocus = usedByFocus;
    forget();
    if (hadFocus && mayFocus) focusCard(cardId);
}

export function focusCard(cardId) {
    ignoreUntilMoved = true;
    cardElement(cardId)?.focus({ preventScroll: true });
}

function forget() {
    clearTimeout(closeTimer);
    closeTimer = 0;
    resized?.disconnect();
    popup = openCard = resized = null;
    usedByFocus = pinned = false;
}

function place(left, top) {
    const fit = (at, size, room) => Math.max(edge, Math.min(at, room - size - edge));
    popup.style.left = `${fit(left, popup.offsetWidth, window.innerWidth)}px`;
    popup.style.top = `${fit(top, popup.offsetHeight, window.innerHeight)}px`;
}

function keepInside() {
    if (popup) place(parseFloat(popup.style.left), parseFloat(popup.style.top));
}

const tell = (what, ...details) => app?.invokeMethodAsync(what, ...details);

function move(e) {
    const isStill = e.clientX === pointer.x && e.clientY === pointer.y;
    pointer = { x: e.clientX, y: e.clientY };
    if (ignoreUntilMoved && !isStill) {
        ignoreUntilMoved = false;
        over(e);
    }
}

function over(e) {
    if (e.pointerType === "touch") return;
    move(e);
    if (ignoreUntilMoved) return;
    const insidePopup = popup?.contains(e.target);
    const card = insidePopup ? null : cardAt(e.target)?.dataset.card ?? null;

    if (insidePopup || (card && card === openCard)) {
        pinned = false;
        clearTimeout(closeTimer);
        closeTimer = 0;
    } else if (popup && !pinned && !closeTimer) {
        closeTimer = setTimeout(() => tell("ClosePopup"), pauseToClose);
    }

    if (card === pendingCard) return;
    clearTimeout(openTimer);
    pendingCard = card;
    if (card && card !== openCard && !pinned)
        openTimer = setTimeout(() => tell("OpenPopup", card, pointer.x, pointer.y, false), pauseToOpen);
}

function away() {
    over({ target: document.documentElement, clientX: pointer.x, clientY: pointer.y });
}

// A press on a card doesn't wait. A press anywhere else means the person has moved on.
function down(e) {
    if (popup?.contains(e.target)) return;
    clearTimeout(openTimer);
    const card = cardAt(e.target)?.dataset.card;
    if (card && e.button === 2) return; // the menu comes next
    if (card && !e.target.closest(".remove")) {
        flip.spin(cardAt(e.target));
        if (card !== openCard) tell("OpenPopup", card, e.clientX, e.clientY, false);
    } else if (popup) {
        tell("ClosePopup");
    }
}

// The browser's own menu is of no use on a card. The menu key on a keyboard comes here too.
function menu(e) {
    const card = cardAt(e.target);
    if (!card || !app) return;
    e.preventDefault();
    clearTimeout(openTimer);
    const box = card.getBoundingClientRect();
    const isInside = e.clientX >= box.left && e.clientX <= box.right && e.clientY >= box.top && e.clientY <= box.bottom;
    tell("OpenMenu", card.dataset.card, isInside ? e.clientX : box.left + gap, isInside ? e.clientY : box.top + gap);
}

const isFileBox = target => target instanceof HTMLInputElement && target.type === "file"; // those take pictures by themselves

function light(card) {
    document.querySelectorAll("[data-card].drop").forEach(c => c !== card && c.classList.remove("drop"));
    card?.classList.add("drop");
}

// Without this a picture that misses the card would replace the whole app.
function drag(e) {
    const card = e.type === "dragover" ? cardAt(e.target) : null;
    light(card);
    if (isFileBox(e.target)) return;
    e.preventDefault();
    if (e.dataTransfer) e.dataTransfer.dropEffect = card ? "copy" : "none";
}

function drop(e) {
    const card = cardAt(e.target);
    light(null);
    if (isFileBox(e.target)) return;
    e.preventDefault();
    if (!card || !app) return;
    clearTimeout(openTimer);
    const file = e.dataTransfer?.files[0];
    // Only the bytes are handed over. They are checked like any other picture.
    tell("DropPicture", card.dataset.card, e.clientX, e.clientY, file?.size ? DotNet.createJSStreamReference(file) : null);
}

function key(e) {
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    if (popup) {
        const step = e.key === "ArrowLeft" ? -1 : e.key === "ArrowRight" ? 1 : 0;
        if (step) {
            e.preventDefault();
            tell("Step", step);
        } else if (e.key === "Escape") {
            e.preventDefault();
            tell("ClosePopup");
        }
        if (step || e.key === "Escape") return;
    }
    if (e.key === "Enter" && e.target instanceof Element && e.target.matches("[data-card]")) {
        e.preventDefault();
        const box = e.target.getBoundingClientRect();
        flip.spin(e.target);
        tell("OpenPopup", e.target.dataset.card, box.right - gap, box.top + box.height / 3, true);
    }
}
