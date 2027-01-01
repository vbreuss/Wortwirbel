"use strict";

(() => {
	const $ = id => document.getElementById(id);
	const SCREENS = { lobby: "lobby", playing: "play", review: "review" };
	const SETTINGS = [["setting-language", "language"], ["setting-size", "size"], ["setting-min-length", "minLength"], ["setting-seconds", "seconds"]];
	/** Words that can be traced on the start page dice, where WORT sits centered over WIRBEL, as indices of the dice. */
	const HERO_WORDS = [["IRRE", [5, 6, 2, 8]], ["ROBE", [6, 1, 7, 8]], ["OBER", [1, 7, 8, 2]], ["LEBT", [9, 8, 7, 3]]];
	const DICTIONARIES = {
		de: { name: "Duden", url: "https://www.duden.de/suchen/dudenonline/" },
		en: { name: "Merriam-Webster", url: "https://www.merriam-webster.com/dictionary/" },
	};
	const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)");
	const darkScheme = matchMedia("(prefers-color-scheme: dark)");

	const storage = {
		get(key) {
			try {
				return localStorage.getItem(key);
			} catch {
				return null;
			}
		},
		set(key, value) {
			try {
				if (value === null) {
					localStorage.removeItem(key);
				} else {
					localStorage.setItem(key, value);
				}
			} catch {
				// Without storage a reload only loses the seat in the room.
			}
		},
	};

	let t = TEXTS[storage.get("wortwirbel.language")] ?? (navigator.language.toLowerCase().startsWith("de") ? TEXTS.de : TEXTS.en);
	let session = readSession();
	let view = null;
	let clockOffset = 0;
	let shownRound = 0;
	let playable = false;
	let toastTimer = 0;
	let currentWord = "";
	let knownWords = new Set();
	let wordCounts = new Map();
	let lastCountdown = null;
	let celebratedRound = 0;
	let revealedRound = 0;
	let reviewRound = 0;
	let shownWord = null;
	let hoveredWord = null;
	let shownTopWords = "";
	let followedWord = null;
	const collapsed = new Set();

	const roomInLink = (new URLSearchParams(location.search).get("raum") ?? "").toUpperCase();
	if (session && roomInLink && session.code !== roomInLink) {
		saveSession(null);
	}

	const connection = new signalR.HubConnectionBuilder().withUrl("hub").withAutomaticReconnect().build();
	const board = createWordBoard($("board"), $("trail"), submitWord, showCurrent);

	function readSession() {
		try {
			return JSON.parse(storage.get("wortwirbel.session"));
		} catch {
			return null;
		}
	}

	function saveSession(value) {
		session = value;
		storage.set("wortwirbel.session", value && JSON.stringify(value));
	}

	function show(screen) {
		document.body.dataset.screen = screen ?? "";
		for (const section of document.querySelectorAll(".screen")) {
			section.hidden = section.id !== screen;
		}
	}

	function toast(text) {
		const element = $("toast");
		element.textContent = text;
		element.classList.add("visible");
		clearTimeout(toastTimer);
		toastTimer = setTimeout(() => element.classList.remove("visible"), 2500);
	}

	function buzz(pattern) {
		try {
			navigator.vibrate?.(pattern);
		} catch {
			// Vibration is only a bonus.
		}
	}

	function element(tag, className, text) {
		const created = document.createElement(tag);
		if (className) {
			created.className = className;
		}
		if (text !== undefined) {
			created.textContent = text;
		}
		return created;
	}

	/** Restarts a CSS animation on an element that stays in the page. */
	function replay(node, className) {
		node.classList.remove(className);
		void node.offsetWidth;
		node.classList.add(className);
	}

	function formatTime(milliseconds) {
		const seconds = Math.max(0, Math.ceil(milliseconds / 1000));
		return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;
	}

	function points(word) {
		const length = word.length;
		return length <= 4 ? 1 : length === 5 ? 2 : length === 6 ? 3 : length === 7 ? 5 : 11;
	}

	/** Umlauts take two tiles, so a typed word is as long as the server counts it. */
	function spell(word) {
		return word.replaceAll("Ä", "AE").replaceAll("Ö", "OE").replaceAll("Ü", "UE");
	}

	function honour(word) {
		return word.length >= 8 ? "gold star" : word.length === 7 ? "gold" : "";
	}

	function colorOf(id) {
		return `var(--p${view.players.find(player => player.id === id)?.color ?? 0})`;
	}

	function nameOf(id) {
		return id === view.myId ? t.me : view.players.find(player => player.id === id)?.name ?? "?";
	}

	function avatar(player) {
		const badge = element("span", "avatar", ([...player.name][0] ?? "?").toUpperCase());
		badge.style.setProperty("--player", colorOf(player.id));
		return badge;
	}

	function isDark() {
		const theme = document.documentElement.dataset.theme;
		return theme ? theme === "dark" : darkScheme.matches;
	}

	function applyTheme(theme) {
		if (theme === "light" || theme === "dark") {
			document.documentElement.dataset.theme = theme;
		}
		$("theme").setAttribute("aria-label", isDark() ? t.themeLight : t.themeDark);
		$("theme").title = $("theme").getAttribute("aria-label");
	}

	function applyTexts() {
		document.documentElement.lang = t.code;
		for (const node of document.querySelectorAll("[data-t]")) {
			node.textContent = t[node.dataset.t];
		}
		for (const option of $("setting-min-length").options) {
			option.textContent = t.letters(Number(option.value));
		}
		for (const option of $("setting-seconds").options) {
			option.textContent = t.minutes(Number(option.value) / 60);
		}
		for (const button of $("language").children) {
			button.setAttribute("aria-pressed", String(button.dataset.language === t.code));
		}
		$("banner").textContent = t.offlineNow;
		applyTheme();
		render();
	}

	function setPlayable(value) {
		if (value !== playable) {
			playable = value;
			board.setEnabled(value);
		}
	}

	function render() {
		if (!view) {
			return;
		}
		const me = view.players.find(player => player.id === view.myId);
		const host = view.players.find(player => player.host);
		show(SCREENS[view.phase]);
		if (view.phase === "playing") {
			renderPlay();
		} else {
			setPlayable(false);
			if (view.phase === "lobby") {
				renderLobby(me, host);
			} else {
				renderReview(me);
			}
		}
	}

	function renderLobby(me, host) {
		$("lobby-code").textContent = view.code;
		$("lobby-players").replaceChildren(...view.players.map(player => {
			const item = element("li", player.connected ? "" : "away");
			item.style.setProperty("--player", colorOf(player.id));
			item.append(avatar(player), element("span", "name", player.name));
			if (player.host) {
				item.append(element("span", "tag", t.host));
			}
			if (!player.connected) {
				item.append(element("span", "tag", t.offline));
			}
			if (view.round > 0) {
				item.append(element("span", "total", t.points(player.total)));
			}
			return item;
		}));
		for (const [id, key] of SETTINGS) {
			$(id).value = String(view.settings[key]);
		}
		$("settings").hidden = !me.host;
		$("settings-summary").hidden = me.host;
		$("settings-summary").textContent = t.summary(view.settings);
		$("start").hidden = !me.host;
		$("lobby-wait").textContent = me.host ? "" : t.waitHost(host?.name ?? "");
	}

	function renderPlay() {
		if (shownRound !== view.round) {
			shownRound = view.round;
			knownWords = new Set(view.myWords);
			wordCounts = new Map(view.players.map(player => [player.id, player.wordCount]));
			lastCountdown = null;
			board.show(view.board);
			playable = false;
			board.setEnabled(false);
		}
		$("my-count").textContent = t.words(view.myWords.length);
		$("my-words").replaceChildren(...[...view.myWords].reverse().map(word => element("li", `${honour(word)} ${knownWords.has(word) ? "" : "new"}`, word)));
		knownWords = new Set(view.myWords);
		$("others").replaceChildren(...view.players.filter(player => player.id !== view.myId).map(player => {
			const item = element("li", (wordCounts.get(player.id) ?? player.wordCount) < player.wordCount ? "bump" : "");
			item.style.setProperty("--player", colorOf(player.id));
			item.title = player.name;
			item.append(avatar(player), element("span", "name", player.name), element("span", "count", String(player.wordCount)));
			wordCounts.set(player.id, player.wordCount);
			return item;
		}));
		$("play-help").hidden = view.round > 1;
		tick();
	}

	function tick() {
		if (view?.phase !== "playing") {
			return;
		}
		const now = Date.now() + clockOffset;
		const untilStart = view.startsAt - now;
		const left = view.endsAt - now;
		const total = view.endsAt - view.startsAt;
		const counting = untilStart > 0;
		const countdown = counting ? String(Math.ceil(untilStart / 1000)) : untilStart > -800 ? t.go : null;
		if (countdown !== lastCountdown) {
			lastCountdown = countdown;
			$("countdown").hidden = countdown === null;
			if (countdown !== null) {
				$("countdown").textContent = countdown;
				replay($("countdown"), "pop");
			}
		}
		$("board").classList.toggle("covered", counting);
		if (!counting && revealedRound !== view.round) {
			revealedRound = view.round;
			replay($("board"), "reveal");
			setTimeout(() => $("board").classList.remove("reveal"), 1600);
		}
		$("time-up").hidden = counting || left > 0;
		$("timer").textContent = formatTime(counting ? total : left);
		$("timebar").style.transform = `scaleX(${counting ? 1 : Math.max(0, left / total)})`;
		$("play").dataset.hurry = counting ? "" : left <= 10000 ? "urgent" : left <= 30000 ? "soon" : "";
		setPlayable(!counting && left > 0);
	}

	function renderReview(me) {
		$("review-title").textContent = t.round(view.round);
		const best = Math.max(...view.players.map(player => player.roundPoints));
		const winners = best > 0 ? view.players.filter(player => player.roundPoints === best) : [];
		$("round-winner").textContent = winners.length ? t.roundWinner(winners.map(player => player.name)) : "";
		$("scores").replaceChildren(...[...view.players].sort((a, b) => b.total - a.total).map(player => {
			const rank = 1 + view.players.filter(other => other.total > player.total).length;
			const item = element("li", rank === 1 && player.total > 0 ? "leader" : "");
			item.style.setProperty("--player", colorOf(player.id));
			item.append(
				element("span", "rank", String(rank)),
				avatar(player),
				element("span", "name", player.name),
				element("span", "gain", `+${player.roundPoints}`),
				element("span", "total", String(player.total)));
			if (player.ready) {
				item.querySelector(".name").append(element("span", "tag ready", t.isReady));
			}
			return item;
		}));
		renderTopWords();
		const players = [me, ...view.players.filter(player => player !== me)];
		$("review-words").replaceChildren(...players.map(player => {
			const words = view.review.filter(word => word.foundBy.includes(player.id));
			const group = element("details", "found-group");
			group.open = !collapsed.has(player.id);
			group.style.setProperty("--player", colorOf(player.id));
			group.addEventListener("toggle", () => group.open ? collapsed.delete(player.id) : collapsed.add(player.id));
			const summary = element("summary");
			summary.append(avatar(player), element("span", "name", player.name), element("span", "gain", t.points(player.roundPoints)));
			const list = element("ul", "verdicts");
			list.append(...words.map(reviewItem));
			if (!words.length) {
				list.append(element("li", "empty", t.noWords));
			}
			group.append(summary, list);
			return group;
		}));
		const waitingFor = view.players.filter(player => player.connected && !player.ready && player !== me).map(player => player.name);
		$("next").textContent = me.ready ? t.notReady : t.ready(view.round + 1);
		$("next").setAttribute("aria-pressed", String(me.ready));
		$("review-wait").textContent = me.ready && waitingFor.length ? t.waitingFor(waitingFor) : "";
		$("to-lobby").hidden = !me.host;
		if (celebratedRound !== view.round && winners.length) {
			celebratedRound = view.round;
			confetti(winners.map(player => getComputedStyle(document.documentElement).getPropertyValue(`--p${player.color}`)));
		}
		showReviewBoard();
	}

	/** Words of 3 or 4 letters are too common to celebrate, even if nobody found a longer one. */
	function topWords() {
		const candidates = view.review.filter(word => !word.rejected && word.word.length >= 5);
		const longest = Math.max(...candidates.map(word => word.word.length));
		return candidates.filter(word => word.word.length === longest);
	}

	function renderTopWords() {
		const words = topWords();
		const key = [view.round, ...words.map(word => word.word)].join(" ");
		const card = $("top-words");
		card.hidden = !words.length;
		card.classList.toggle("reveal", key !== shownTopWords);
		shownTopWords = key;
		card.replaceChildren(element("h3", "", t.topWords(words.length)), ...words.map(word => {
			const entry = element("div", "top-word");
			const show = element("button", "dice");
			show.type = "button";
			show.setAttribute("aria-label", word.word);
			show.append(...[...word.word].map((letter, index) => {
				const die = element("span", "die", letter);
				die.style.setProperty("--i", index);
				die.style.setProperty("--tilt", `${((index * 7) % 5 - 2) * 1.3}deg`);
				return die;
			}));
			show.addEventListener("click", () => {
				shownWord = followedWord = word.word;
				showReviewBoard();
				replay($("review-trail"), "draw");
			});
			const finders = element("span", "finders");
			finders.append(...word.foundBy.map(id => {
				const player = view.players.find(player => player.id === id);
				const finder = element("span", "finder");
				finder.append(avatar(player), player.name);
				return finder;
			}), element("span", "points-badge", word.shared ? t.shared : `+${word.points}`));
			entry.append(show, finders);
			return entry;
		}));
	}

	/** Shows the round's board in the review, with the path of the word tapped last, so everyone can see what they overlooked. */
	function showReviewBoard() {
		const board = $("review-board");
		if (reviewRound !== view.round) {
			reviewRound = view.round;
			shownWord = null;
			followedWord = null;
			hoveredWord = null;
			board.style.setProperty("--size", view.board.size);
			board.replaceChildren(...view.board.tiles.map((letter, index) => {
				const tile = element("div", "tile", letter === "QU" ? "Qu" : letter);
				tile.style.setProperty("--tilt", `${((index * 7) % 5 - 2) * 1.3}deg`);
				return tile;
			}));
		}
		const top = topWords();
		if (!top.some(entry => entry.word === followedWord)) {
			const next = top[0]?.word ?? null;
			if (shownWord === followedWord) {
				shownWord = next;
				replay($("review-trail"), "draw");
			}
			followedWord = next;
		}
		const word = view.review.find(entry => entry.word === (hoveredWord ?? shownWord));
		const path = word ? tracePath(view.board, word.word) : [];
		[...board.children].forEach((tile, index) => tile.classList.toggle("picked", path.includes(index)));
		drawTrail($("review-trail"), board, path);
		$("review-shown").textContent = word ? `${word.word} · ${word.foundBy.map(nameOf).join(", ")}` : t.tapToShow;
		if (word) {
			$("review-shown").append(" · ", dictionaryLink(word.word));
		}
		for (const button of document.querySelectorAll(".verdicts .word")) {
			button.setAttribute("aria-pressed", String(button.textContent === shownWord));
		}
	}

	function dictionaryLink(word) {
		const dictionary = DICTIONARIES[view.settings.language];
		const link = element("a", "", `${dictionary.name} ↗`);
		link.href = dictionary.url + encodeURIComponent(word.toLowerCase());
		link.target = "_blank";
		link.rel = "noopener noreferrer";
		return link;
	}

	function reviewItem(word) {
		const mine = word.foundBy.includes(view.myId);
		const rejectedByMe = word.rejectedBy.includes(view.myId);
		const item = element("li", word.shared ? "shared" : word.rejected ? "rejected" : word.rejectedBy.length ? "doubted" : "");
		const label = element("span", "label");
		const show = element("button", `word ${word.rejected ? "" : honour(word.word)}`, word.word);
		show.type = "button";
		show.addEventListener("click", () => {
			shownWord = shownWord === word.word ? null : word.word;
			showReviewBoard();
		});
		show.addEventListener("pointerenter", event => {
			if (event.pointerType === "mouse") {
				hoveredWord = word.word;
				showReviewBoard();
			}
		});
		show.addEventListener("pointerleave", () => {
			hoveredWord = null;
			showReviewBoard();
		});
		label.append(show);
		if (!word.shared && word.rejectedBy.length) {
			const doubters = element("span", "doubters", "✗ ");
			word.rejectedBy.forEach((id, index) => {
				const name = element("span", "", nameOf(id));
				name.style.color = colorOf(id);
				doubters.append(index ? ", " : "", name);
			});
			label.append(doubters);
		}
		item.append(label, element("span", "worth", word.shared ? t.shared : word.rejected ? t.rejected : `+${word.points}`));
		if (!word.shared) {
			const vote = element("button", mine ? "vote strike" : "vote", mine ? (rejectedByMe ? t.unstrike : t.strike) : "✗");
			const hint = mine ? t.withdraw(word.word) : t.doubt(word.word);
			vote.type = "button";
			vote.title = hint;
			vote.setAttribute("aria-label", hint);
			vote.setAttribute("aria-pressed", String(rejectedByMe));
			vote.addEventListener("click", () => invoke("Vote", word.word, !rejectedByMe));
			item.append(vote);
		}
		return item;
	}

	function confetti(colors, quick = false) {
		if (reducedMotion.matches) {
			return;
		}
		const layer = element("div", quick ? "confetti quick" : "confetti");
		for (let i = 0; i < (quick ? 30 : 90); i++) {
			const piece = element("i");
			piece.style.left = `${Math.random() * 100}%`;
			piece.style.background = i % 4 ? colors[i % colors.length] : "var(--sun)";
			piece.style.animationDelay = `${Math.random() * (quick ? 0.2 : 0.5)}s`;
			piece.style.setProperty("--drift", `${(Math.random() * 2 - 1) * 140}px`);
			piece.style.setProperty("--spin", `${Math.random() * 900 - 450}deg`);
			layer.append(piece);
		}
		document.body.append(layer);
		setTimeout(() => layer.remove(), 4000);
	}

	function showCurrent(word) {
		currentWord = word;
		$("current").classList.remove("ok", "bad", "cheer");
		$("current-word").textContent = word;
		$("current-points").textContent = view && word.length >= view.settings.minLength ? `+${points(word)}` : "";
	}

	async function invoke(method, ...args) {
		try {
			return await connection.invoke(method, ...args);
		} catch {
			toast(t.offlineNow);
			return null;
		}
	}

	async function submitWord(word, picked) {
		word = spell(word);
		const path = picked.length ? picked : tracePath(view.board, word);
		const result = await invoke("SubmitWord", word);
		if (result === null) {
			return;
		}
		const accepted = result === "accepted";
		const cheer = accepted && honour(word) !== "";
		board.flash(cheer ? path : picked, cheer ? "gold" : accepted ? "ok" : "bad");
		buzz(cheer ? 120 : accepted ? 15 : [30, 40, 30]);
		if (cheer && word.length >= 8) {
			confetti([colorOf(view.myId)], true);
		}
		if (!currentWord) {
			$("current-word").textContent = word;
			$("current-points").textContent = accepted ? `+${points(word)}` : "";
			$("current").classList.toggle("cheer", cheer);
			replay($("current"), accepted ? "ok" : "bad");
		}
		if (!accepted) {
			toast(t.results[result]);
		}
	}

	function playerName() {
		const name = $("name").value.trim();
		storage.set("wortwirbel.name", name);
		return name;
	}

	async function enter(method, ...args) {
		const result = await invoke(method, ...args);
		if (!result) {
			return;
		}
		if (result.error) {
			toast(t.errors[result.error]);
			return;
		}
		saveSession({ code: result.code, playerId: result.playerId });
		history.replaceState(null, "", `?raum=${result.code}`);
	}

	function backHome() {
		saveSession(null);
		view = null;
		shownRound = 0;
		setPlayable(false);
		history.replaceState(null, "", location.pathname);
		$("code").value = "";
		show("home");
	}

	async function leave() {
		await invoke("Leave");
		backHome();
	}

	function roomLink() {
		return `${location.origin}${location.pathname}?raum=${view.code}`;
	}

	/** Uses the fastest of a few round trips, because the slower ones mostly measure waiting in the network. */
	async function syncClock() {
		let fastest = Infinity;
		for (let i = 0; i < 5; i++) {
			const sent = Date.now();
			const serverTime = await connection.invoke("ServerTime");
			const received = Date.now();
			if (received - sent < fastest) {
				fastest = received - sent;
				clockOffset = serverTime - (sent + received) / 2;
			}
		}
	}

	async function online() {
		$("banner").hidden = true;
		try {
			await syncClock();
			if (!session) {
				if (!view) {
					show("home");
				}
				return;
			}
			const result = await connection.invoke("Rejoin", session.code, session.playerId);
			if (result.error) {
				backHome();
				toast(t.errors[result.error]);
			}
		} catch {
			$("banner").hidden = false;
		}
	}

	async function connect() {
		try {
			await connection.start();
		} catch {
			$("banner").hidden = false;
			setTimeout(connect, 3000);
			return;
		}
		await online();
	}

	connection.on("state", next => {
		view = next;
		render();
	});
	connection.onreconnecting(() => {
		$("banner").hidden = false;
	});
	connection.onreconnected(online);
	connection.onclose(() => {
		$("banner").hidden = false;
		setTimeout(connect, 3000);
	});

	for (const button of $("language").children) {
		button.addEventListener("click", () => {
			t = TEXTS[button.dataset.language];
			storage.set("wortwirbel.language", t.code);
			applyTexts();
		});
	}
	$("theme").addEventListener("click", () => {
		const theme = isDark() ? "light" : "dark";
		storage.set("wortwirbel.theme", theme);
		applyTheme(theme);
	});
	$("create").addEventListener("click", () => enter("CreateRoom", playerName(), t.code));
	$("join-form").addEventListener("submit", event => {
		event.preventDefault();
		enter("JoinRoom", $("code").value, playerName());
	});
	$("code").addEventListener("input", () => {
		$("code").value = $("code").value.toUpperCase().replace(/[^A-Z]/g, "");
	});
	$("lobby-code").addEventListener("click", async () => {
		replay($("lobby-code"), "pop");
		try {
			await navigator.clipboard.writeText(roomLink());
			toast(t.copied);
		} catch {
			toast(roomLink());
		}
	});
	$("share").hidden = !navigator.share;
	$("share").addEventListener("click", () => navigator.share({ title: "Wortwirbel", text: t.shareText, url: roomLink() }).catch(() => {}));
	for (const [id] of SETTINGS) {
		$(id).addEventListener("change", () => invoke("UpdateSettings", {
			language: $("setting-language").value,
			size: Number($("setting-size").value),
			minLength: Number($("setting-min-length").value),
			seconds: Number($("setting-seconds").value),
		}));
	}
	$("start").addEventListener("click", () => invoke("StartRound"));
	$("next").addEventListener("click", () => invoke("Ready", !view.players.find(player => player.id === view.myId).ready));
	$("to-lobby").addEventListener("click", () => invoke("OpenLobby"));
	$("leave-lobby").addEventListener("click", leave);
	$("leave-review").addEventListener("click", leave);
	addEventListener("resize", () => {
		if (view?.phase === "review") {
			showReviewBoard();
		}
	});

	$("name").value = storage.get("wortwirbel.name") ?? "";
	$("code").value = roomInLink;
	applyTheme(storage.get("wortwirbel.theme"));
	applyTexts();
	show(session ? null : "home");
	setInterval(tick, 200);
	connect();

	const heroDice = { children: [...document.querySelectorAll(".hero .die")] };
	let heroIndex = 0;

	function showHeroWord() {
		const [word, path] = HERO_WORDS[heroIndex];
		heroDice.children.forEach((die, index) => die.classList.toggle("picked", path.includes(index)));
		$("hero-word").textContent = word;
		replay($("hero-word").parentElement, "pop");
		replay($("hero-trail"), "draw");
	}

	/** Follows the bobbing dice, so the trail stays on them. */
	function followHeroDice() {
		if (document.body.dataset.screen === "home") {
			drawTrail($("hero-trail"), heroDice, HERO_WORDS[heroIndex][1]);
		}
		requestAnimationFrame(followHeroDice);
	}

	showHeroWord();
	followHeroDice();
	setInterval(() => {
		heroIndex = (heroIndex + 1) % HERO_WORDS.length;
		showHeroWord();
	}, 3000);
})();
