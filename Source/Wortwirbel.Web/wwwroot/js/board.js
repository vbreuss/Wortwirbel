"use strict";

const isNeighbour = (size, a, b) => a !== b
	&& Math.abs(Math.floor(a / size) - Math.floor(b / size)) <= 1
	&& Math.abs((a % size) - (b % size)) <= 1;

/** Connects the middles of the given tiles with a line, so a word's path can be followed across the board. */
function drawTrail(trail, board, path) {
	const area = trail.getBoundingClientRect();
	const points = path.map(index => {
		const box = board.children[index].getBoundingClientRect();
		return `${box.left - area.left + box.width / 2},${box.top - area.top + box.height / 2}`;
	});
	trail.setAttribute("viewBox", `0 0 ${area.width} ${area.height}`);
	trail.firstElementChild.setAttribute("points", points.join(" "));
}

/** Finds the tiles a word was traced through, the same way the server checks it, or an empty list. */
function tracePath(board, word) {
	const used = new Set();
	const visit = (index, at) => {
		const tile = board.tiles[index];
		if (used.has(index) || !word.startsWith(tile, at)) {
			return null;
		}
		const next = at + tile.length;
		if (next === word.length) {
			return [index];
		}
		used.add(index);
		for (let neighbour = 0; neighbour < board.tiles.length; neighbour++) {
			const rest = isNeighbour(board.size, index, neighbour) ? visit(neighbour, next) : null;
			if (rest) {
				used.delete(index);
				return [index, ...rest];
			}
		}
		used.delete(index);
		return null;
	};
	for (let index = 0; index < board.tiles.length; index++) {
		const path = visit(index, 0);
		if (path) {
			return path;
		}
	}
	return [];
}

/**
 * Draws the letter dice and turns input into words: a drag across neighbouring tiles, taps on one tile after another
 * (tapping the last one again sends the word), or typing on a keyboard. A trail connects the picked tiles.
 */
function createWordBoard(element, trail, onWord, onChange) {
	let size = 0;
	let tiles = [];
	let path = [];
	let typed = "";
	let pointer = null;
	let moved = false;
	let sendOnRelease = false;
	let enabled = false;

	const word = () => typed || path.map(index => tiles[index]).join("");

	const adjacent = (a, b) => isNeighbour(size, a, b);

	function update() {
		for (const tile of element.children) {
			tile.classList.toggle("picked", path.includes(Number(tile.dataset.index)));
		}
		drawTrail(trail, element, path);
		onChange(word());
	}

	function clear() {
		path = [];
		typed = "";
		update();
	}

	function send() {
		const sent = word();
		const picked = [...path];
		clear();
		if (sent) {
			onWord(sent, picked);
		}
	}

	/** Diagonal drags pass close to the corners of two other tiles, so a move only counts near a tile's middle. */
	function tileAt(x, y, nearMiddle) {
		const tile = document.elementFromPoint(x, y)?.closest(".tile");
		if (!tile || !element.contains(tile)) {
			return null;
		}
		const box = tile.getBoundingClientRect();
		if (nearMiddle && Math.hypot(x - box.left - box.width / 2, y - box.top - box.height / 2) > box.width * 0.42) {
			return null;
		}
		return Number(tile.dataset.index);
	}

	element.addEventListener("pointerdown", event => {
		const index = enabled ? tileAt(event.clientX, event.clientY, false) : null;
		if (index === null) {
			return;
		}
		event.preventDefault();
		element.setPointerCapture(event.pointerId);
		pointer = event.pointerId;
		moved = false;
		typed = "";
		const last = path.at(-1);
		sendOnRelease = index === last;
		if (index !== last) {
			path = path.length && adjacent(last, index) && !path.includes(index) ? [...path, index] : [index];
		}
		update();
	});

	element.addEventListener("pointermove", event => {
		if (event.pointerId !== pointer) {
			return;
		}
		const index = tileAt(event.clientX, event.clientY, true);
		if (index === null || index === path.at(-1)) {
			return;
		}
		if (index === path.at(-2)) {
			path.pop();
		} else if (adjacent(path.at(-1), index) && !path.includes(index)) {
			path.push(index);
		} else {
			return;
		}
		moved = true;
		sendOnRelease = false;
		update();
	});

	element.addEventListener("pointerup", event => {
		if (event.pointerId !== pointer) {
			return;
		}
		pointer = null;
		if (moved || sendOnRelease) {
			send();
		}
	});

	element.addEventListener("pointercancel", () => {
		pointer = null;
		clear();
	});

	document.addEventListener("keydown", event => {
		if (!enabled || event.ctrlKey || event.metaKey || event.altKey || event.target.closest?.("input, select, textarea")) {
			return;
		}
		if (event.key === "Enter") {
			send();
		} else if (event.key === "Backspace") {
			if (typed) {
				typed = typed.slice(0, -1);
			} else {
				path.pop();
			}
			update();
		} else if (event.key === "Escape") {
			clear();
		} else if (/^\p{L}$/u.test(event.key)) {
			path = [];
			typed += event.key.toUpperCase();
			update();
		} else {
			return;
		}
		event.preventDefault();
	});

	return {
		show(board) {
			size = board.size;
			tiles = board.tiles;
			element.style.setProperty("--size", size);
			element.replaceChildren(...tiles.map((letter, index) => {
				const tile = document.createElement("div");
				tile.className = "tile";
				tile.dataset.index = index;
				tile.style.setProperty("--i", index);
				tile.style.setProperty("--tilt", `${((index * 7) % 5 - 2) * 1.3}deg`);
				tile.textContent = letter === "QU" ? "Qu" : letter;
				return tile;
			}));
			clear();
		},
		setEnabled(value) {
			enabled = value;
			element.classList.toggle("disabled", !value);
			if (!value) {
				pointer = null;
				clear();
			}
		},
		flash(indices, kind) {
			const flashed = indices.map(index => element.children[index]);
			flashed.forEach((tile, step) => {
				tile.style.setProperty("--step", step);
				tile.classList.add(kind);
			});
			setTimeout(() => flashed.forEach(tile => tile.classList.remove(kind)), kind === "gold" ? 650 + indices.length * 50 : 450);
		},
	};
}
