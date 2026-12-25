// What the plugin adds to the web client: the schedule, drawn while the channel keeps playing behind it, a remote to change
// channels, the CRT look for any video, and 24 hours of a series from its page.
(() => {
    'use strict';

    const PX_PER_MINUTE = 9;
    const MINUTE = 60_000;
    const DAY = 24 * 60 * MINUTE;
    const DAYS = 7;

    const style = `
        #ntvGuide { position: fixed; inset: auto 0 0 0; max-height: 64vh; z-index: 99999; display: flex; flex-direction: column; gap: .7em;
            padding: 2.4em 1.4em 1.2em; box-sizing: border-box; color: #ece8dc; background: linear-gradient(transparent, rgba(16, 16, 14, .94) 3em);
            font-size: 1rem; cursor: default !important; accent-color: #ffb547; }
        #ntvStation { display: flex; align-items: center; gap: .6em; flex: none; margin: 0 .8em 0 .5em; font-weight: 600; }
        #ntvStation img { max-width: 5em; max-height: 2.2em; object-fit: contain; }
        #ntvStation + .pageTitle { opacity: .8; min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        @media (max-width: 40em) { #ntvStation { margin-right: .5em; } #ntvStation img + span { display: none; } }
        .cardImageContainer[style*="tag=ntv"] { background-size: contain !important; }
        #ntvGuide, .ntv-sheet { animation: ntv-in .22s cubic-bezier(.2, .8, .2, 1); }
        @keyframes ntv-in { from { opacity: 0; transform: translateY(1.2em); } }
        #ntvGuide .material-icons, .ntv-sheet .material-icons { font-size: 1.4em; line-height: 1; }
        #ntvGuide * { box-sizing: border-box; }
        #ntvGuide button, #ntvGuide input { font: inherit; color: inherit; cursor: pointer !important; }
        #ntvGuide :focus-visible { outline: 3px solid #fff; outline-offset: -3px; }
        #ntvGuide .ntv-info { display: flex; gap: 1.4em; height: 7.2em; padding-right: 3.4em; text-shadow: 0 1px 3px #000; }
        #ntvGuide .ntv-text { flex: 1; min-width: 0; }
        #ntvGuide .ntv-info img { height: 100%; max-width: 13em; border-radius: .5em; object-fit: cover; }
        #ntvGuide .ntv-info small { color: #ffb547; font-weight: 600; }
        #ntvGuide .ntv-info h2 { margin: .1em 0; font-size: 1.6em; line-height: 1.2; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        #ntvGuide .ntv-info p { margin: 0; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; max-width: 70ch; }
        #ntvGuide .ntv-bar { display: flex; align-items: center; gap: .5em; }
        #ntvGuide .ntv-days { display: flex; gap: .4em; min-width: 0; overflow-x: auto; scrollbar-width: none; }
        #ntvGuide .ntv-days::-webkit-scrollbar { display: none; }
        #ntvGuide .ntv-bar input { flex: 0 1 15em; min-width: 8em; padding: .45em .9em; border: 1px solid #55534a; border-radius: 2em; background: #1c1c19; cursor: text !important; }
        #ntvGuide .ntv-chip { padding: .45em .9em; border: 1px solid #55534a; border-radius: 2em; background: #1c1c19; white-space: nowrap; flex: none; }
        #ntvGuide input::placeholder { color: #a29e91; opacity: 1; }
        #ntvGuide .ntv-chip:hover, .ntv-sheet button:hover { border-color: #a29e91; }
        #ntvGuide .ntv-chip[aria-pressed=true] { background: #ffb547; border-color: #ffb547; color: #1a1206; }
        #ntvGuide .ntv-found { color: #cfcabb; font-size: .9em; }
        #ntvGuide .ntv-close { position: absolute; top: 2.2em; right: 1.4em; display: grid; place-items: center; width: 2.75em; height: 2.75em; padding: 0;
            border: 1px solid #55534a; border-radius: 50%; background: #1c1c19; }
        #ntvGuide .ntv-close:hover { border-color: #a29e91; }
        #ntvGuide .ntv-grid { flex: 0 1 auto; min-height: 0; overflow: auto; border-radius: .6em; background: #171715; overscroll-behavior: contain;
            scrollbar-color: #55534a transparent; scrollbar-width: thin; }
        #ntvGuide .ntv-line { display: flex; width: max-content; }
        #ntvGuide .ntv-hours { position: sticky; top: 0; z-index: 3; background: #171715; }
        #ntvGuide .ntv-name { position: sticky; left: 0; z-index: 2; width: 15em; flex: none; display: flex; align-items: center; gap: .6em;
            padding: .3em .8em; border: 0; background: #171715; text-align: left; font-weight: 600; }
        #ntvGuide .ntv-name b { min-width: 1.2em; color: #ffb547; font-size: 1.3em; font-variant-numeric: tabular-nums; }
        #ntvGuide .ntv-watching span { color: #ffb547; }
        #ntvGuide button.ntv-name:hover { background: #23231f; }
        #ntvGuide .ntv-name img { max-width: 3.2em; max-height: 2.4em; object-fit: contain; }
        #ntvGuide .ntv-track { position: relative; flex: none; width: ${DAY / MINUTE * PX_PER_MINUTE}px; height: 3.9em; overflow: hidden; overflow: clip; }
        #ntvGuide .ntv-hours .ntv-track { height: 1.9em; }
        #ntvGuide .ntv-hours .ntv-track span { position: absolute; top: .35em; color: #a29e91; font-size: .85em; }
        #ntvGuide .ntv-program { position: absolute; top: .2em; bottom: .2em; padding: .3em .6em; border: 0; border-right: 3px solid #171715; border-radius: .5em;
            background: #2a2a25; text-align: left; overflow: hidden; overflow: clip; }
        #ntvGuide .ntv-program:hover { background: #3a3a33; }
        #ntvGuide .ntv-program span { display: block; position: sticky; left: 15.6rem; width: fit-content; max-width: 100%; box-sizing: border-box; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; font-weight: 600; }
        #ntvGuide .ntv-program span + span { font-weight: 400; font-size: .85em; opacity: .85; }
        #ntvGuide .ntv-short span { display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; white-space: normal; line-height: 1.25; }
        #ntvGuide .ntv-extra { background: #37335c; }
        #ntvGuide .ntv-extra:hover { background: #474278; }
        #ntvGuide .ntv-past { opacity: .5; }
        #ntvGuide .ntv-now, #ntvGuide .ntv-now:hover { background: #ffb547; color: #1a1206; }
        #ntvGuide .ntv-dim { opacity: .2; }
        #ntvGuide .ntv-clock { position: absolute; top: 0; bottom: 0; width: 2px; background: #ff4d3d; pointer-events: none; z-index: 1; }
        #ntvGuide .ntv-empty { padding: 2em; text-align: center; }
        #ntvGuide .ntv-empty button { margin-top: 1em; }
        #ntvCrt { position: absolute; inset: 0; margin: auto; width: min(100%, 177.78vh); max-height: 100%; aspect-ratio: 16 / 9; overflow: hidden; pointer-events: none; }
        #ntvCrt::before { content: ""; position: absolute; inset: var(--ntv-top) 0 0; background: repeating-linear-gradient(180deg,
            rgba(0, 0, 0, var(--ntv-dark)) 0 var(--ntv-line), transparent var(--ntv-line) var(--ntv-gap)); }
        #ntvCrt.ntv-vignette::after, #ntvCrt.ntv-curvature::after { content: ""; position: absolute; inset: 0; }
        #ntvCrt.ntv-vignette::after { background: radial-gradient(ellipse at center, transparent 50%, rgba(0, 0, 0, .7) 100%); }
        #ntvCrt.ntv-curvature::after { background: radial-gradient(ellipse at center, transparent 60%, rgba(0, 0, 0, .5) 100%);
            box-shadow: inset 0 0 80px rgba(0, 0, 0, .6), inset 0 0 30px rgba(0, 0, 0, .4); }
        #ntvCrt.ntv-vignette.ntv-curvature::after { background: radial-gradient(ellipse at center, transparent 40%, rgba(0, 0, 0, .8) 100%); }
        #ntvCrt.ntv-animated::before { animation: ntv-roll .6s var(--ntv-steps) infinite; }
        @keyframes ntv-roll { to { transform: translateY(var(--ntv-gap)); } }
        .ntv-sheet { position: fixed; right: 1.4em; bottom: 8em; z-index: 99999; width: 19em; max-width: calc(100vw - 2.8em); box-sizing: border-box;
            display: flex; flex-direction: column; gap: .8em; padding: 1.1em; border: 1px solid #55534a; border-radius: .8em; color: #ece8dc; background: #171715;
            box-shadow: 0 12px 32px rgba(0, 0, 0, .5); cursor: default !important; }
        .ntv-sheet header, .ntv-sheet .ntv-looks { display: flex; align-items: center; gap: .4em; }
        .ntv-sheet header h2 { flex: 1; margin: 0; font-size: 1.15em; }
        .ntv-sheet header button { display: grid; place-items: center; width: 2.5em; height: 2.5em; padding: 0; border-radius: 50%; }
        .ntv-sheet .ntv-looks button { flex: 1; }
        .ntv-sheet button[aria-pressed=true] { background: #ffb547; border-color: #ffb547; color: #1a1206; }
        .ntv-sheet label { min-height: 1.8em; cursor: pointer !important; }
        .ntv-sheet .ntv-range > span { display: flex; justify-content: space-between; font-variant-numeric: tabular-nums; }
        .ntv-sheet label { display: flex; justify-content: space-between; align-items: center; gap: 1em; }
        .ntv-sheet label.ntv-range { flex-direction: column; align-items: stretch; gap: .3em; }
        .ntv-sheet button { padding: .5em 1em; border: 1px solid #55534a; border-radius: 2em; font: inherit; color: inherit; background: #2a2a25; cursor: pointer !important; }
        .ntv-sheet input { accent-color: #ffb547; cursor: pointer !important; }
        .ntv-sheet input[type=checkbox] { width: 1.2em; height: 1.2em; }
        .ntv-sheet :focus-visible { outline: 3px solid #fff; outline-offset: 2px; }
        .ntv-sheet :disabled { opacity: .4; }
        .ntv-sheet header h2 small { display: block; color: #cfcabb; font-size: .75em; font-weight: 400; overflow-wrap: anywhere; }
        #ntvDay { width: 26em; max-width: calc(100vw - 2em); box-sizing: border-box; padding: 1.2em; border: 1px solid #55534a; border-radius: .8em;
            color: #ece8dc; background: #171715; font-size: 1rem; }
        #ntvDay::backdrop { background: rgba(0, 0, 0, .6); }
        #ntvDay header { display: flex; align-items: center; gap: .6em; }
        #ntvDay h2 { flex: 1; margin: 0; font-size: 1.25em; line-height: 1.3; }
        #ntvDay button { border: 1px solid #55534a; font: inherit; color: inherit; background: #2a2a25; cursor: pointer; }
        #ntvDay button:hover { border-color: #a29e91; }
        #ntvDay button:disabled { opacity: .5; cursor: default; }
        #ntvDay :focus-visible { outline: 3px solid #fff; outline-offset: 2px; }
        #ntvDay header button { display: grid; place-items: center; flex: none; width: 2.75em; height: 2.75em; padding: 0; border-radius: 50%; }
        #ntvDay .ntv-choice { display: flex; align-items: center; gap: 1em; width: 100%; margin-top: .8em; padding: .9em 1em; border-radius: .6em; text-align: left; }
        #ntvDay .ntv-choice .material-icons { color: #ffb547; font-size: 1.8em; }
        #ntvDay .ntv-choice b, #ntvDay .ntv-choice small { display: block; }
        #ntvDay .ntv-choice small { margin-top: .2em; color: #cfcabb; font-size: .9em; line-height: 1.4; }
        #ntvDay p { margin: .9em 0 0; }
        #ntvDay p:empty { display: none; }
        .ntv-sheet .ntv-key { display: flex; align-items: center; gap: .8em; width: 100%; padding: .6em .9em; border-radius: .6em; text-align: left; }
        .ntv-sheet .ntv-key .material-icons { color: #ffb547; }
        .ntv-sheet .ntv-key b, .ntv-sheet .ntv-key small, .ntv-sheet label small { display: block; }
        .ntv-sheet .ntv-key small, .ntv-sheet label small, .ntv-sheet p { margin: .1em 0 0; color: #cfcabb; font-size: .85em; font-weight: 400; line-height: 1.4; overflow-wrap: anywhere; }
        .ntv-sheet .ntv-pair { display: flex; gap: .4em; }
        #ntvLogo { position: absolute; object-fit: contain; object-position: right bottom; opacity: .55; transition: opacity .6s; pointer-events: none; }
        #ntvZap { position: fixed; inset: 0; z-index: 99998; pointer-events: none; color: #ffb547; text-align: right; text-shadow: 0 0 .5em #000, 0 2px 3px #000; }
        #ntvZap canvas { position: absolute; inset: 0; width: 100%; height: 100%; image-rendering: pixelated; background: #000; transition: opacity .3s; }
        #ntvZap canvas.ntv-waiting { filter: brightness(.3); }
        #ntvZap div { position: absolute; top: 5em; right: 2em; left: 2em; }
        #ntvZap b { display: block; font: 700 4.5em/1 ui-monospace, Consolas, monospace; font-variant-numeric: tabular-nums; }
        #ntvZap span { display: block; margin-top: .3em; font-size: 1.4em; font-weight: 600; color: #ece8dc; }
        #ntvNotice { position: fixed; left: 50%; bottom: 9em; transform: translateX(-50%); z-index: 99999; display: flex; align-items: center; gap: 1.2em; box-sizing: border-box;
            max-width: calc(100vw - 2em); padding: .8em .9em .8em 1.4em; border: 1px solid #55534a; border-radius: .8em; color: #ece8dc; background: #171715; }
        #ntvNotice button { flex: none; min-height: 2.75em; padding: 0 1.2em; border: 0; border-radius: 2em; font: inherit; font-weight: 600; color: #1a1206; background: #ffb547; cursor: pointer; }
        #ntvNotice button:focus-visible { outline: 3px solid #fff; outline-offset: 2px; }
        .btnNostalgiaCrt { font-weight: 700; font-size: 1em; letter-spacing: .05em; }
        .btnNostalgiaCrt[aria-pressed=true] { color: #ffb547; }
        @media (max-width: 45em) {
            #ntvGuide { max-height: 72vh; padding: 2em .7em .7em; }
            #ntvGuide .ntv-info { height: 8em; }
            #ntvGuide .ntv-info p { -webkit-line-clamp: 1; }
            #ntvGuide .ntv-info h2 { font-size: 1.3em; }
            #ntvGuide .ntv-info img { display: none; }
            #ntvGuide .ntv-close { top: 1.6em; right: .7em; }
            #ntvGuide .ntv-bar { flex-wrap: wrap; }
            #ntvGuide .ntv-days { flex: 0 0 100%; }
            #ntvGuide .ntv-bar input { flex: 1 1 8em; }
            #ntvGuide .ntv-chip, #ntvGuide .ntv-bar input { min-height: 2.75em; }
            #ntvGuide .ntv-name { width: 7em; gap: .4em; padding: .3em .5em; font-size: .85em; }
            #ntvGuide .ntv-name img { display: none; }
            #ntvGuide .ntv-program span { left: 6.5rem; }
            .ntv-sheet { right: 1em; bottom: 1em; left: 1em; width: auto; max-width: none; gap: .4em; padding: .8em 1em; }
            .ntv-sheet label { min-height: 2.5em; }
        }
        @media (max-height: 32em) {
            #ntvGuide { max-height: 92vh; padding-top: 1em; background: rgba(16, 16, 14, .94); }
            #ntvGuide .ntv-info { height: 5em; }
            #ntvGuide .ntv-info p, #ntvGuide .ntv-info img { display: none; }
            #ntvGuide .ntv-close { top: .8em; }
            .ntv-sheet { bottom: 1em; max-height: calc(100vh - 2em); overflow: auto; }
        }
        @media (prefers-reduced-motion: reduce) {
            #ntvGuide, .ntv-sheet, #ntvCrt.ntv-animated::before { animation: none; }
        }`;

    let panel = null;
    let channels = [];
    let playing = null;
    let day = 0;
    let onlyExtras = false;
    let found = [];
    let opener = null;
    let timer;
    let request = 0;

    // Text is always set as text, never parsed as HTML.
    function el(tag, props, ...children) {
        const node = document.createElement(tag);
        Object.entries(props || {}).forEach(([key, value]) => {
            if (key.startsWith('on')) node.addEventListener(key.slice(2), value);
            else if (key === 'role' || key.includes('-')) node.setAttribute(key, value);
            else node[key] = value;
        });
        node.append(...children.filter(child => child !== null && child !== undefined));
        return node;
    }

    const chip = (text, onclick, pressed) => {
        const node = el('button', { type: 'button', className: 'ntv-chip', onclick }, text);
        if (pressed !== undefined) node.setAttribute('aria-pressed', String(pressed));
        return node;
    };
    const icon = name => el('span', { className: `material-icons ${name}`, 'aria-hidden': 'true' });
    // Clicks must not reach the player, where they pause.
    const shield = node => ['click', 'dblclick', 'mousedown', 'mouseup', 'pointerdown', 'pointerup', 'wheel', 'touchstart', 'touchend']
        .forEach(name => node.addEventListener(name, event => event.stopPropagation(), { passive: true }));
    // Creating a formatter takes far longer than using it, and a day has thousands of hours to write.
    const hourFormat = new Intl.DateTimeFormat([], { hour: '2-digit', minute: '2-digit' });
    const shortFormat = new Intl.DateTimeFormat([], { hour: 'numeric', minute: '2-digit' });
    const hour = value => hourFormat.format(new Date(value));
    // Without "a. m.", which does not fit in the blocks.
    const shortHour = value => shortFormat.formatToParts(new Date(value))
        .filter(part => part.type !== 'dayPeriod').map(part => part.value).join('').trim();
    const find = selector => panel.querySelector(selector);
    const isExtra = program => program.Kind !== 'Episode';
    const onAir = program => program.start <= Date.now() && program.end > Date.now();

    function dayStart(offset) {
        const date = new Date();
        date.setHours(0, 0, 0, 0);
        date.setDate(date.getDate() + offset);
        return date.getTime();
    }

    function dayName(offset) {
        if (offset < 2) return ['Hoy', 'Mañana'][offset];
        const name = new Date(dayStart(offset)).toLocaleDateString('es', { weekday: 'short', day: 'numeric' });
        return name.charAt(0).toUpperCase() + name.slice(1);
    }

    function episodeText(program) {
        const number = program.Kind !== 'Episode' || program.Episode == null ? '' : `T${program.Season}E${program.Episode}`;
        const kind = { Special: 'Especial', Movie: 'Película' }[program.Kind];
        return [kind, number, program.EpisodeTitle].filter(Boolean).join(' · ');
    }

    async function fetchGuide(start, end) {
        const rows = await ApiClient.getJSON(ApiClient.getUrl('NostalgiaTV/Guide', { start: new Date(start).toISOString(), end: new Date(end).toISOString() }));
        rows.forEach(row => row.Programs.forEach(program => {
            program.start = Date.parse(program.StartUtc);
            program.end = Date.parse(program.EndUtc);
        }));
        return rows;
    }

    /** This browser's own session: it tells what is playing and accepts play orders. */
    async function ownSession() {
        const sessions = await ApiClient.getJSON(ApiClient.getUrl('Sessions', { deviceId: ApiClient.deviceId() }));
        return sessions.find(session => session.NowPlayingItem) || sessions[0];
    }

    async function playChannel(itemId) {
        const session = await ownSession();
        await ApiClient.ajax({ type: 'POST', url: ApiClient.getUrl(`Sessions/${session.Id}/Playing`, { playCommand: 'PlayNow', itemIds: itemId }) });
    }

    function tune(channel) {
        close();
        if (channel.ItemId && channel.ItemId !== playing) zap(channel);
    }

    const describe = (...content) => find('.ntv-info').replaceChildren(el('div', { className: 'ntv-text' }, ...content));

    /** What choosing this programme does, or when it starts. */
    function hintFor(channel, program) {
        if (onAir(program)) return channel.ItemId === playing ? 'Lo estás viendo' : 'Al aire: elígelo para verlo';
        const minutes = Math.ceil((program.start - Date.now()) / MINUTE);
        if (minutes <= 0) return 'Ya pasó';
        if (minutes < 60) return `Empieza en ${minutes} min`;
        return minutes < 12 * 60 ? `Empieza en ${Math.floor(minutes / 60)} h ${minutes % 60} min` : '';
    }

    async function show(channel, program) {
        const mine = ++request;
        const overview = el('p', {});
        describe(
            el('small', {}, [`${channel.Number} ${channel.Name}`, `${hour(program.start)} a ${hour(program.end)}`, hintFor(channel, program)].filter(Boolean).join(' · ')),
            el('h2', {}, program.Title),
            el('div', {}, episodeText(program)),
            overview);
        const item = await ApiClient.getItem(ApiClient.getCurrentUserId(), program.ItemId).catch(() => null);
        if (mine !== request || !item || !panel) return;
        overview.textContent = item.Overview || '';
        if (item.ImageTags?.Primary) {
            find('.ntv-info').append(el('img', { alt: '', src: ApiClient.getUrl(`Items/${item.Id}/Images/Primary`, { maxHeight: 240, tag: item.ImageTags.Primary }) }));
        }
    }

    /** "2005", "2005-01" or "2005-01-31", in words. */
    function dateText(value) {
        const [year, month, date] = value.split('-').map(Number);
        if (!month) return value;
        return new Date(year, month - 1, date || 1).toLocaleDateString('es', { year: 'numeric', month: 'long', day: date ? 'numeric' : undefined });
    }

    function showChannel(channel) {
        request++;
        const dates = [channel.StartDate && `Desde ${dateText(channel.StartDate)}`, channel.EndDate && `hasta ${dateText(channel.EndDate)}`].filter(Boolean).join(' ');
        describe(
            el('small', {}, `Canal ${channel.Number} · ${channel.ItemId === playing ? 'Lo estás viendo' : 'Elígelo para verlo'}`),
            el('h2', {}, channel.Name),
            el('div', {}, dates.charAt(0).toUpperCase() + dates.slice(1)),
            el('p', { title: channel.History }, channel.History));
    }

    function programBlock(channel, program, from) {
        const left = Math.max(program.start, from);
        const right = Math.min(program.end, from + DAY);
        const short = right - left < 16 * MINUTE;
        const block = el('button', {
            type: 'button', className: 'ntv-program' + (isExtra(program) ? ' ntv-extra' : '') + (short ? ' ntv-short' : ''),
            title: `${hour(program.start)} ${program.Title}\n${episodeText(program)}`,
            onfocus: () => show(channel, program),
            onclick: () => { if (onAir(program)) tune(channel); else show(channel, program); }
        }, el('span', {}, program.Title), short ? null : el('span', {}, `${shortHour(program.start)} · ${episodeText(program)}`));
        block.style.left = `${(left - from) / MINUTE * PX_PER_MINUTE}px`;
        block.style.width = `${(right - left) / MINUTE * PX_PER_MINUTE}px`;
        block.program = program;
        return block;
    }

    const logoOf = channel => channel.ItemId
        ? el('img', { alt: '', onerror: event => event.target.remove(), src: ApiClient.getUrl(`Items/${channel.ItemId}/Images/Primary`, { maxHeight: 80 }) })
        : null;

    function channelName(channel) {
        return el('button', { type: 'button', className: 'ntv-name' + (channel.ItemId === playing ? ' ntv-watching' : ''), title: 'Ver este canal', onfocus: () => showChannel(channel), onmouseenter: () => showChannel(channel), onclick: () => tune(channel) },
            el('b', {}, String(channel.Number)), logoOf(channel), el('span', {}, channel.Name));
    }

    function draw() {
        const from = dayStart(day);
        const grid = find('.ntv-grid');
        if (!channels.some(channel => channel.Programs.length)) {
            grid.replaceChildren(el('div', { className: 'ntv-empty' }, 'No hay canales con programación para este día.'));
            return;
        }
        const hours = el('div', { className: 'ntv-track' }, ...Array.from({ length: 48 }, (_, index) => {
            const mark = el('span', {}, hour(from + index * 30 * MINUTE));
            mark.style.left = `${index * 30 * PX_PER_MINUTE}px`;
            return mark;
        }));
        grid.replaceChildren(
            el('div', { className: 'ntv-line ntv-hours' }, el('div', { className: 'ntv-name' }), hours),
            ...channels.map(channel => el('div', { className: 'ntv-line' }, channelName(channel),
                el('div', { className: 'ntv-track' }, ...channel.Programs.map(program => programBlock(channel, program, from))))));
        tick();
        filter();
    }

    /** Marks what is on air and where the day is. */
    function tick() {
        const now = Date.now();
        panel.querySelectorAll('.ntv-clock').forEach(line => line.remove());
        panel.querySelectorAll('.ntv-program').forEach(block => {
            block.classList.toggle('ntv-now', onAir(block.program));
            block.classList.toggle('ntv-past', block.program.end <= now);
        });
        if (day !== 0) return;
        panel.querySelectorAll('.ntv-track').forEach(track => {
            const line = el('i', { className: 'ntv-clock' });
            line.style.left = `${(now - dayStart(0)) / MINUTE * PX_PER_MINUTE}px`;
            track.append(line);
        });
    }

    /** Dims what does not match and says how much does. */
    function filter() {
        const plain = text => (text || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
        const text = plain(find('input').value.trim());
        const active = Boolean(text) || onlyExtras;
        found = [...panel.querySelectorAll('.ntv-program')].filter(block => {
            const program = block.program;
            const matches = (!onlyExtras || isExtra(program)) && (!text || plain(program.Title).includes(text) || plain(program.EpisodeTitle).includes(text));
            block.classList.toggle('ntv-dim', !matches);
            return active && matches;
        }).sort((a, b) => a.program.start - b.program.start);
        find('.ntv-found').textContent = !active ? '' : found.length ? `${found.length} en el día` : 'Nada este día: prueba con otro';
    }

    /** Brings the next match into view: first what is on or still to come, then around the day. */
    function goToMatch(after) {
        const next = found.find(block => after ? block.program.start > after.start : block.program.end > Date.now()) || found[0];
        if (!next) return null;
        next.scrollIntoView({ block: 'nearest', inline: 'center' });
        show(channels.find(channel => channel.Programs.includes(next.program)), next.program);
        return next.program;
    }

    /** Starts on the channel being watched; on other days, at eight in the morning. */
    function goToNow() {
        const grid = find('.ntv-grid');
        const rows = [...grid.querySelectorAll('.ntv-line:not(.ntv-hours)')];
        const row = rows[Math.max(0, channels.findIndex(channel => channel.ItemId === playing))];
        row?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
        const time = day === 0 ? Date.now() : dayStart(day) + 8 * 60 * MINUTE;
        const block = [...row?.querySelectorAll('.ntv-program') || []].find(one => one.program.end > time);
        // From the beginning of the programme, unless it began so long ago that the present would be out of sight.
        const left = (time - dayStart(day)) / MINUTE * PX_PER_MINUTE;
        grid.scrollLeft = Math.max(Math.min(left - 60, block ? block.offsetLeft - 6 : left), left - grid.clientWidth / 3);
        // While searching, the day changes but the search goes on.
        if (found.length) goToMatch();
        else if (block) {
            // A page without the focus does not announce it, and the details would stay empty.
            show(channels[rows.indexOf(row)], block.program);
            block.focus({ preventScroll: true });
        }
    }

    async function load(offset) {
        day = offset;
        find('.ntv-days').replaceChildren(...Array.from({ length: DAYS }, (_, index) => chip(dayName(index), () => load(index), index === day)));
        find('.ntv-days [aria-pressed=true]').scrollIntoView({ block: 'nearest', inline: 'nearest' });
        try {
            const [rows, session] = await Promise.all([fetchGuide(dayStart(offset), dayStart(offset) + DAY), ownSession().catch(() => null)]);
            if (!panel || day !== offset) return;
            channels = rows;
            playing = session?.NowPlayingItem?.Id || null;
            draw();
            goToNow();
        } catch {
            if (panel && day === offset) find('.ntv-grid').replaceChildren(el('div', { className: 'ntv-empty' }, 'No se pudo cargar la programación.', el('br'), chip('Reintentar', () => load(offset))));
        }
    }

    /** Arrow keys walk the grid, so that remotes work too. False leaves the key to the browser. */
    function move(key) {
        const here = document.activeElement;
        const line = here?.closest?.('.ntv-line');
        if (!line) {
            if (!panel.contains(here)) {
                find('.ntv-program, .ntv-days button')?.focus();
                return true;
            }
            if (key === 'ArrowDown') {
                (found.find(block => block.program.end > Date.now()) || found[0] || find('.ntv-now') || find('.ntv-program'))?.focus();
                return true;
            }
            // In the search box these keys move the cursor, while there is text.
            if (key === 'ArrowUp' || (here.tagName === 'INPUT' && here.value)) return key === 'ArrowUp';
            const controls = [...panel.querySelectorAll('.ntv-bar button, .ntv-bar input')];
            controls[controls.indexOf(here) + (key === 'ArrowLeft' ? -1 : 1)]?.focus();
            return true;
        }
        let target;
        if (key === 'ArrowLeft') target = here.previousElementSibling || line.firstElementChild;
        else if (key === 'ArrowRight') target = here.program ? here.nextElementSibling : line.querySelector('.ntv-now') || line.querySelector('.ntv-program');
        else {
            const other = key === 'ArrowUp' ? line.previousElementSibling : line.nextElementSibling;
            if (other?.classList.contains('ntv-hours')) target = find('.ntv-days [aria-pressed=true]');
            else if (here.program) target = [...other?.querySelectorAll('.ntv-program') || []].find(block => block.program.end > Math.max(here.program.start, dayStart(day)));
            else target = other?.firstElementChild;
        }
        if (target?.matches('button')) {
            target.focus({ preventScroll: true });
            target.scrollIntoView({ block: 'nearest', inline: target.program ? 'center' : 'nearest' });
        }
        return true;
    }

    // Runs before the player's own shortcuts: while the schedule is open, keys belong to it.
    function onKey(event) {
        if (day24) {
            onDayKey(event);
            return;
        }
        if (crtPanel) {
            onCrtKey(event);
            return;
        }
        if (!panel) {
            const plainKey = !event.ctrlKey && !event.metaKey && !event.altKey && !event.target.closest?.('input, textarea, select');
            if (plainKey && onZapKey(event)) {
                event.preventDefault();
                event.stopImmediatePropagation();
                return;
            }
            if (plainKey && event.key?.toLowerCase() === 'g' && document.querySelector('#videoOsdPage:not(.hide) .btnNostalgiaGuide')) {
                event.preventDefault();
                event.stopImmediatePropagation();
                open();
            }
            return;
        }
        const inSearch = event.target.tagName === 'INPUT';
        // 461 and 10009 are the back buttons of LG and Samsung remotes.
        if (event.key === 'Escape' || event.key === 'GoBack' || [461, 10009].includes(event.keyCode) || (event.key === 'Backspace' && !inSearch)) {
            event.preventDefault();
            close();
        } else if (!inSearch && event.key?.toLowerCase() === 'g' && !event.ctrlKey && !event.metaKey && !event.altKey) {
            close();
        } else if (event.key?.startsWith('Arrow') && move(event.key)) {
            event.preventDefault();
        }
        event.stopImmediatePropagation();
    }

    function open() {
        if (panel || !window.ApiClient) return;
        closeCrt();
        opener = document.activeElement;
        onlyExtras = false;
        const extras = chip('Especiales y películas', () => {
            onlyExtras = !onlyExtras;
            extras.setAttribute('aria-pressed', String(onlyExtras));
            filter();
            goToMatch();
        }, false);
        let match = null;
        const search = el('input', {
            type: 'search', placeholder: 'Buscar en el día', 'aria-label': 'Buscar en la programación del día',
            oninput: () => { filter(); match = goToMatch(); },
            onkeydown: event => { if (event.key === 'Enter') match = goToMatch(match); }
        });
        panel = el('section', { id: 'ntvGuide', role: 'dialog', 'aria-label': 'Horarios' },
            el('div', { className: 'ntv-info' }),
            el('div', { className: 'ntv-bar' },
                el('div', { className: 'ntv-days' }),
                search,
                extras,
                el('span', { className: 'ntv-found', role: 'status' }),
                el('button', { type: 'button', className: 'ntv-close', title: 'Cerrar (Esc)', 'aria-label': 'Cerrar horarios', onclick: close }, icon('close'))),
            el('div', { className: 'ntv-grid' }, el('div', { className: 'ntv-empty' }, 'Cargando…')));
        shield(panel);
        document.body.append(panel);
        timer = setInterval(tick, 30_000);
        load(0);
    }

    function close() {
        if (!panel) return;
        clearInterval(timer);
        panel.remove();
        panel = null;
        found = [];
        opener?.focus?.({ preventScroll: true });
    }

    // The look of old tube televisions. Each browser remembers its own: one for all the channels, and one for each series or
    // movie, which starts turned off.
    const CRT_KEY = 'ntv.crt';
    const CRT_TITLES_KEY = 'ntv.crt.titles';
    // Farther apart they no longer look like the lines of a tube.
    const MAX_DENSITY = 5;
    const CRT_DEFAULTS = { enabled: true, curvature: true, vignette: true, animated: false, intensity: 20, density: 1 };
    const CRT_LOOKS = {
        Suave: { enabled: true, curvature: false, vignette: false, animated: false, intensity: 10, density: 1 },
        Normal: CRT_DEFAULTS,
        Fuerte: { enabled: true, curvature: true, vignette: true, animated: true, intensity: 50, density: 1 }
    };
    const crt = { ...CRT_DEFAULTS };
    let crtPanel = null;
    /** The series or movie being watched; null on a channel. */
    let crtTitle = null;

    function stored(key) {
        try { return JSON.parse(localStorage.getItem(key)) || {}; } catch { return {}; }
    }

    function useCrtOf(title) {
        crtTitle = title;
        const own = title ? stored(CRT_TITLES_KEY)[title.id] : null;
        Object.assign(crt, CRT_DEFAULTS);
        [stored(CRT_KEY), title ? { enabled: false } : {}, own || {}].forEach(look =>
            Object.keys(crt).forEach(key => { if (typeof look[key] === typeof crt[key]) crt[key] = look[key]; }));
        crt.density = Math.min(crt.density, MAX_DENSITY);
    }

    function drawCrt() {
        const picture = document.querySelector('.videoPlayerContainer');
        document.querySelector('#ntvCrt')?.remove();
        // Jellyfin keeps earlier pages of the player around, hidden.
        document.querySelectorAll('.btnNostalgiaCrt').forEach(button => button.setAttribute('aria-pressed', String(crt.enabled)));
        if (!picture || !crt.enabled) return;
        const layer = el('div', { id: 'ntvCrt', 'aria-hidden': 'true' });
        // Over the picture and not over its black bars. Channels are always 16:9; the files of old series often are not.
        const video = picture.querySelector('video');
        if (video && ['cover', 'fill'].includes(getComputedStyle(video).objectFit)) Object.assign(layer.style, { width: '100%', height: '100%', aspectRatio: 'auto' });
        else if (video?.videoWidth) {
            const ratio = video.videoWidth / video.videoHeight;
            Object.assign(layer.style, { width: `min(100%, ${ratio * 100}vh)`, aspectRatio: String(ratio) });
        }
        ['curvature', 'vignette', 'animated'].forEach(key => layer.classList.toggle(`ntv-${key}`, crt[key]));
        layer.style.setProperty('--ntv-dark', crt.intensity / 100);
        picture.append(layer);
        // Whole pixels of the screen, starting at a whole one: with page zoom or display scaling, CSS pixels are not,
        // and some lines would be thicker or closer than others.
        const scale = window.devicePixelRatio || 1;
        // The closest possible is one dark pixel and one lit: anything finer blends into plain gray.
        const gap = crt.density === 1 ? 2 : Math.max(2, Math.round(crt.density * 2 * scale));
        const top = layer.getBoundingClientRect().top * scale;
        layer.style.setProperty('--ntv-line', `${Math.min(gap - 1, Math.max(1, Math.floor(scale))) / scale}px`);
        layer.style.setProperty('--ntv-gap', `${gap / scale}px`);
        layer.style.setProperty('--ntv-top', `${(Math.floor(top) - top - gap) / scale}px`);
        layer.style.setProperty('--ntv-steps', `steps(${gap})`);
    }

    function setCrt(changes) {
        Object.assign(crt, changes);
        const [key, value] = crtTitle ? [CRT_TITLES_KEY, { ...stored(CRT_TITLES_KEY), [crtTitle.id]: crt }] : [CRT_KEY, crt];
        try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* Private mode: only for this visit. */ }
        syncCrtPanel();
        drawCrt();
    }

    function syncCrtPanel() {
        crtPanel?.querySelectorAll('input').forEach(input => {
            const value = crt[input.name];
            if (input.type === 'checkbox') input.checked = value;
            else {
                input.value = value;
                input.previousElementSibling.lastElementChild.textContent = value + (input.name === 'intensity' ? ' %' : '');
            }
            input.disabled = input.name !== 'enabled' && !crt.enabled;
        });
        crtPanel?.querySelectorAll('.ntv-looks button').forEach(button => {
            const look = CRT_LOOKS[button.textContent];
            button.setAttribute('aria-pressed', String(Object.keys(look).every(key => look[key] === crt[key])));
        });
    }

    function toggleCrtPanel() {
        if (crtPanel) {
            const wasRemote = crtPanel.classList.contains('ntv-remote');
            closeCrt();
            if (!wasRemote) return;
        }
        const toggle = (name, text) => el('label', {}, text, el('input', { type: 'checkbox', name, onchange: event => setCrt({ [name]: event.target.checked }) }));
        const range = (name, text, min, max) => el('label', { className: 'ntv-range' }, el('span', {}, text, el('span', {})),
            el('input', { type: 'range', name, min, max, oninput: event => setCrt({ [name]: event.target.valueAsNumber }) }));
        crtPanel = el('section', { className: 'ntv-sheet', role: 'dialog', 'aria-label': 'Imagen CRT' },
            el('header', {}, el('h2', {}, 'Imagen CRT', el('small', {}, crtTitle ? `Solo en ${crtTitle.name}` : 'En todos los canales')),
                el('button', { type: 'button', title: 'Cerrar (Esc)', 'aria-label': 'Cerrar', onclick: closeCrt }, icon('close'))),
            toggle('enabled', 'Efecto CRT'),
            el('div', { className: 'ntv-looks', role: 'group', 'aria-label': 'Estilos' },
                ...Object.keys(CRT_LOOKS).map(name => chip(name, () => setCrt(CRT_LOOKS[name]), false))),
            toggle('curvature', 'Curvatura'),
            toggle('vignette', 'Oscurecer bordes'),
            toggle('animated', 'Animar las líneas'),
            range('intensity', 'Intensidad de las líneas', 0, 100),
            range('density', 'Separación de las líneas', 1, MAX_DENSITY));
        syncCrtPanel();
        shield(crtPanel);
        document.body.append(crtPanel);
        crtPanel.querySelector('input').focus();
    }

    function closeCrt() {
        if (!crtPanel) return;
        const wasRemote = crtPanel.classList.contains('ntv-remote');
        crtPanel.remove();
        crtPanel = null;
        document.querySelector(`#videoOsdPage:not(.hide) .${wasRemote ? 'btnNostalgiaRemote' : 'btnNostalgiaCrt'}`)?.focus({ preventScroll: true });
    }

    /** Up and down change control, so that remotes work; left and right are left to the sliders. */
    function onCrtKey(event) {
        if (event.key === 'Escape' || event.key === 'GoBack' || event.key === 'Backspace' || [461, 10009].includes(event.keyCode)) {
            event.preventDefault();
            closeCrt();
        } else if (event.key === 'ArrowUp' || event.key === 'ArrowDown') {
            event.preventDefault();
            // The looks are one row, and so are the two keys for the channel: up and down enter it and leave it.
            const controls = [...crtPanel.querySelectorAll('input:enabled, header button, .ntv-looks button:first-child, .ntv-key:enabled:not(.ntv-pair .ntv-key + .ntv-key)')];
            const here = document.activeElement.closest('.ntv-looks, .ntv-pair')?.firstElementChild || document.activeElement;
            const next = controls.indexOf(here) + (event.key === 'ArrowUp' ? -1 : 1);
            controls[Math.min(Math.max(next, 0), controls.length - 1)].focus();
        } else if ((event.key === 'ArrowLeft' || event.key === 'ArrowRight') && document.activeElement.closest('.ntv-looks, .ntv-pair')) {
            event.preventDefault();
            document.activeElement[event.key === 'ArrowLeft' ? 'previousElementSibling' : 'nextElementSibling']?.focus();
        }
        event.stopImmediatePropagation();
    }

    // The television: what each channel airs now, and what its remote does.
    const LOGO_KEY = 'ntv.logo';
    /** The picture arrives this much later than the clock says, because of what the player keeps ahead. */
    const DELAY = 1500;
    const STATIC = 450;
    const REFRESH = 10 * MINUTE;
    let lineup = [];
    /** The channel being watched; null for anything else. */
    let tuned = null;
    let last = null;
    let before = null;
    let clock;
    let checked = 0;
    let sleepAt = null;
    let notice = null;

    const fetchProgrammes = () => fetchGuide(Date.now() - MINUTE, Date.now() + DAY / 2);
    const wantsLogo = () => { try { return localStorage.getItem(LOGO_KEY) !== 'off'; } catch { return true; } };
    const programNow = () => {
        const time = Date.now() - DELAY;
        return tuned?.Programs.find(program => program.start <= time && program.end > time) || tuned?.Programs[0];
    };

    function setTuned(channel, rows) {
        tuned = channel || null;
        clearInterval(clock);
        if (!channel) {
            cancelSleep();
            drawLogo();
            return;
        }
        lineup = rows.filter(row => row.ItemId);
        checked = Date.now();
        if (channel.Id !== last?.Id) [before, last] = [last, channel];
        clock = setInterval(everySecond, 1000);
        everySecond();
    }

    function everySecond() {
        if (!document.querySelector('.videoPlayerContainer') && !zapTo) {
            setTuned(null);
            return;
        }
        drawLogo();
        if (Date.now() - checked > REFRESH && !zapTo) {
            // Somebody may have changed the schedule, and what is known of it runs out.
            checked = Date.now();
            fetchProgrammes().then(rows => {
                const channel = rows.find(row => row.Id === tuned?.Id);
                if (channel && !zapTo) setTuned(channel, rows);
            }).catch(() => { /* Next time. */ });
        }
        if (!sleepAt) return;
        const left = sleepAt - Date.now();
        if (left <= 0) {
            cancelSleep();
            ownSession().then(session => ApiClient.ajax({ type: 'POST', url: ApiClient.getUrl(`Sessions/${session.Id}/Playing/Stop`) })).catch(() => { /* It keeps playing. */ });
        } else if (left <= MINUTE && !notice) {
            const stay = el('button', { type: 'button', onclick: cancelSleep }, 'Seguir viendo');
            notice = el('div', { id: 'ntvNotice', role: 'alert' }, el('span', {}, 'La TV se apaga al terminar este programa.'), stay);
            shield(notice);
            document.body.append(notice);
            if (!panel && !crtPanel) stay.focus({ preventScroll: true });
        }
    }

    function cancelSleep() {
        sleepAt = null;
        notice?.remove();
        notice = null;
    }

    /** In a corner of the program itself, which may be narrower than the channel. Its announcements already have the logo. */
    function drawLogo() {
        const picture = document.querySelector('.videoPlayerContainer');
        let logo = document.querySelector('#ntvLogo');
        if (!picture || !tuned || tuned.LogoInVideo || !wantsLogo()) {
            logo?.remove();
            return;
        }
        if (logo?.channel !== tuned.Id || logo.parentElement !== picture) {
            logo?.remove();
            // What cannot be loaded stays hidden: removing it would ask for it again every second.
            logo = el('img', {
                id: 'ntvLogo', alt: '', channel: tuned.Id, onerror: event => { event.target.hidden = true; },
                src: ApiClient.getUrl(`Items/${tuned.ItemId}/Images/Primary`, { maxHeight: 240 })
            });
            const crtLayer = picture.querySelector('#ntvCrt');
            if (crtLayer) crtLayer.before(logo); else picture.append(logo);
        }
        const program = programNow();
        const time = Date.now() - DELAY;
        const ratio = program?.Ratio || 16 / 9;
        const { clientWidth, clientHeight } = picture;
        const frame = Math.min(clientHeight, clientWidth * 9 / 16);
        const width = Math.min(frame * 16 / 9, frame * ratio);
        const height = width / ratio;
        Object.assign(logo.style, {
            maxWidth: `${frame * .2}px`, height: `${frame * .1}px`,
            right: `${(clientWidth - width) / 2 + frame * .05}px`, bottom: `${(clientHeight - height) / 2 + frame * .06}px`,
            opacity: program?.CardSeconds && time >= program.end - program.CardSeconds * 1000 ? 0 : ''
        });
    }

    let zapTo = null;
    let leaving;
    let zapTimer;
    let snow;
    let dialed = '';

    /** The number in the corner and, while the channel changes, the snow. */
    function showZap(number, text, withSnow) {
        let screen = document.querySelector('#ntvZap');
        if (!screen) {
            screen = el('div', { id: 'ntvZap', role: 'status' }, el('div', {}, el('b', {}), el('span', {})));
            document.body.append(screen);
        }
        screen.querySelector('b').textContent = number;
        screen.querySelector('span').textContent = text;
        if (withSnow && !screen.querySelector('canvas')) {
            const canvas = el('canvas', { width: 160, height: 90 });
            screen.prepend(canvas);
            const context = canvas.getContext('2d');
            const image = context.createImageData(canvas.width, canvas.height);
            const pixels = new Uint32Array(image.data.buffer);
            const fall = () => {
                for (let index = 0; index < pixels.length; index++) {
                    const gray = Math.random() * 200 | 0;
                    pixels[index] = 0xff000000 | gray << 16 | gray << 8 | gray;
                }
                context.putImageData(image, 0, 0);
            };
            fall();
            clearInterval(snow);
            if (!matchMedia('(prefers-reduced-motion: reduce)').matches) snow = setInterval(fall, 60);
        }
    }

    function hideSnow() {
        clearInterval(snow);
        document.querySelector('#ntvZap canvas')?.remove();
    }

    function endZap(delay) {
        zapTo = null;
        dialed = '';
        clearTimeout(zapTimer);
        zapTimer = setTimeout(() => {
            hideSnow();
            document.querySelector('#ntvZap')?.remove();
        }, delay);
    }

    /** Waits a moment before tuning, so that pressing the key several times runs through the channels. */
    function zap(channel) {
        if (!channel) return;
        dialed = '';
        zapTo = channel;
        clearTimeout(zapTimer);
        const changes = channel.Id !== tuned?.Id;
        showZap(channel.Number, channel.Name, changes);
        if (!changes) {
            hideSnow();
            endZap(2000);
            return;
        }
        const canvas = document.querySelector('#ntvZap canvas');
        canvas.classList.remove('ntv-waiting');
        zapTimer = setTimeout(async () => {
            canvas.classList.add('ntv-waiting');
            // The new video hides the snow; if it never comes, neither does the snow stay.
            zapTimer = setTimeout(() => endZap(0), 20_000);
            leaving = document.querySelector('.videoPlayerContainer video')?.currentSrc;
            try { await playChannel(channel.ItemId); } catch {
                if (zapTo !== channel) return;
                hideSnow();
                showZap(channel.Number, 'No se pudo cambiar de canal');
                endZap(3000);
            }
        }, STATIC);
    }

    function zapBy(step) {
        const here = lineup.findIndex(channel => channel.Id === (zapTo || tuned)?.Id);
        zap(lineup[(here + step + lineup.length) % lineup.length]);
    }

    function dial(digit) {
        dialed = (dialed + digit).slice(-4);
        clearTimeout(zapTimer);
        showZap(dialed, '');
        const mayGoOn = lineup.some(channel => String(channel.Number).startsWith(dialed) && String(channel.Number) !== dialed);
        if (mayGoOn) zapTimer = setTimeout(endDial, 1500);
        else endDial();
    }

    function endDial() {
        const channel = lineup.find(one => String(one.Number) === dialed);
        if (channel) zap(channel);
        else {
            showZap(dialed, 'No hay ningún canal con ese número');
            endZap(2000);
        }
    }

    /** The keys of a remote, on one of these channels. A lone 0 goes back to the previous one. */
    function onZapKey(event) {
        if (!tuned || !lineup.length || !(zapTo || document.querySelector('#videoOsdPage:not(.hide)'))) return false;
        if (event.key === 'PageUp' || event.key === 'ChannelUp') zapBy(1);
        else if (event.key === 'PageDown' || event.key === 'ChannelDown') zapBy(-1);
        else if (event.key === '0' && !dialed && !lineup.some(channel => channel.Number === 0)) zap(before);
        else if (/^[0-9]$/.test(event.key)) dial(event.key);
        else if (event.key === 'Enter' && dialed) endDial();
        else return false;
        return true;
    }

    /** The whole file, from the library: there it can be paused and skipped. */
    async function playFromStart(program, status) {
        try {
            const session = await ownSession();
            await ApiClient.ajax({ type: 'POST', url: ApiClient.getUrl(`Sessions/${session.Id}/Playing`, { playCommand: 'PlayNow', itemIds: program.ItemId, startPositionTicks: 0 }) });
            closeCrt();
        } catch (error) {
            status.textContent = error?.status === 403 ? 'Tu usuario no puede ver este programa fuera del canal.' : 'No se pudo abrir. Inténtalo otra vez.';
        }
    }

    function toggleRemote() {
        if (crtPanel) {
            const wasRemote = crtPanel.classList.contains('ntv-remote');
            closeCrt();
            if (wasRemote) return;
        }
        if (!tuned) return;
        const program = programNow();
        const status = el('p', { role: 'status' });
        const key = (name, title, text, onclick, disabled) => el('button', { type: 'button', className: 'ntv-key', onclick, disabled: Boolean(disabled) },
            icon(name), el('span', {}, el('b', {}, title), text ? el('small', {}, text) : null));
        const toggle = (title, text, checked, onToggle) => el('label', {}, el('span', {}, title, text ? el('small', {}, text) : null),
            el('input', { type: 'checkbox', checked, onchange: event => onToggle(event.target.checked) }));
        const change = step => () => { closeCrt(); zapBy(step); };
        crtPanel = el('section', { className: 'ntv-sheet ntv-remote', role: 'dialog', 'aria-label': 'Control de TV' },
            el('header', {}, el('h2', {}, 'Control de TV', el('small', {}, `${tuned.Number} · ${tuned.Name}`)),
                el('button', { type: 'button', title: 'Cerrar (Esc)', 'aria-label': 'Cerrar', onclick: closeCrt }, icon('close'))),
            el('div', { className: 'ntv-pair' },
                key('keyboard_arrow_up', 'Canal +', '', change(1), lineup.length < 2), key('keyboard_arrow_down', 'Canal −', '', change(-1), lineup.length < 2)),
            key('undo', 'Volver al canal anterior', before ? `${before.Number} · ${before.Name}` : 'Todavía no has cambiado de canal', () => { closeCrt(); zap(before); }, !before),
            key('replay', 'Ver desde el inicio', program ? [program.Title, episodeText(program)].filter(Boolean).join(' · ') : '', () => playFromStart(program, status), !program),
            toggle('Apagar al terminar este programa', program ? `A las ${hour(program.end)}` : '', Boolean(sleepAt), on => {
                cancelSleep();
                if (on) sleepAt = program.end;
            }),
            tuned.LogoInVideo ? null : toggle('Logo en la esquina', '', wantsLogo(), on => {
                try { localStorage.setItem(LOGO_KEY, on ? 'on' : 'off'); } catch { /* Private mode: it stays as it was. */ }
                drawLogo();
            }),
            el('p', {}, 'Con teclado: escribe el número del canal, cambia con Re Pág y Av Pág, o vuelve al anterior con 0.'),
            status);
        shield(crtPanel);
        document.body.append(crtPanel);
        crtPanel.querySelector('.ntv-key:enabled')?.focus();
    }

    const playerButton = (name, title, onclick, ...content) => el('button', {
        type: 'button', className: `${name} autoSize paper-icon-button-light`, title, 'aria-label': title, onclick
    }, ...content);

    /** Next to the title of the player, which only names the program. */
    function showStation(channel) {
        document.querySelector('#ntvStation')?.remove();
        if (channel) document.querySelector('.skinHeader .pageTitle')?.before(el('div', { id: 'ntvStation' }, logoOf(channel), el('span', {}, channel.Name)));
    }

    /** Adds the CRT look to the player and, while it shows one of these channels, the schedule. */
    async function offerInPlayer(page) {
        for (let attempt = 0; attempt < 15 && page.isConnected && !page.classList.contains('hide'); attempt++) {
            try {
                const item = (await ownSession())?.NowPlayingItem;
                if (item) {
                    // Films and episodes are no channel: the schedule is not even asked for.
                    const rows = item.Type === 'TvChannel' ? await fetchProgrammes() : [];
                    const channel = rows.find(row => row.ItemId === item.Id);
                    const title = channel ? null : { id: item.SeriesId || item.Id, name: item.SeriesName || item.Name };
                    if (title?.id !== crtTitle?.id) closeCrt();
                    useCrtOf(title);
                    showStation(channel);
                    setTuned(channel, rows);
                    const offer = (name, wanted, create) => {
                        const existing = page.querySelector(`.${name}`);
                        if (!wanted) existing?.remove();
                        else if (!existing) page.querySelector('.osdTimeText')?.after(create());
                    };
                    offer('btnNostalgiaGuide', channel, () => playerButton('btnNostalgiaGuide', 'Horarios (G)', open,
                        el('span', { className: 'xlargePaperIconButton material-icons calendar_view_day', 'aria-hidden': 'true' })));
                    offer('btnNostalgiaRemote', channel, () => playerButton('btnNostalgiaRemote', 'Control de TV', toggleRemote,
                        el('span', { className: 'xlargePaperIconButton material-icons settings_remote', 'aria-hidden': 'true' })));
                    offer('btnNostalgiaCrt', !channel?.CrtInVideo, () => playerButton('btnNostalgiaCrt', 'Imagen CRT', toggleCrtPanel, 'CRT'));
                    if (channel?.CrtInVideo) document.querySelector('#ntvCrt')?.remove();
                    else drawCrt();
                    return;
                }
            } catch (error) {
                // No access to Live TV: asking again does not help. Anything else may be ready in a moment.
                if ([401, 403].includes(error?.status)) return;
            }
            await new Promise(resolve => setTimeout(resolve, 1000));
        }
    }

    // 24 hours of one series, from its page.
    let day24 = null;

    async function offerOnSeries(page) {
        const id = new URLSearchParams(location.hash.split('?')[1]).get('id');
        page.querySelector('.btnNostalgiaDay')?.remove();
        if (!id || !window.ApiClient) return;
        const series = await ApiClient.getItem(ApiClient.getCurrentUserId(), id).catch(() => null);
        if (series?.Type !== 'Series' || page.querySelector('.btnNostalgiaDay') || !location.hash.includes(id)) return;
        page.querySelector('.mainDetailButtons .btnShuffle')?.after(el('button', {
            type: 'button', className: 'button-flat detailButton emby-button btnNostalgiaDay', title: '24 horas de esta serie', 'aria-label': '24 horas de esta serie',
            onclick: () => askDay(series)
        }, el('div', { className: 'detailButton-content' }, el('span', { className: 'material-icons detailButton-icon live_tv', 'aria-hidden': 'true' }))));
    }

    async function askDay(series) {
        const user = await ApiClient.getCurrentUser().catch(() => null);
        if (day24) return;
        const status = el('p', { role: 'status' });
        const choice = (name, title, text, start) => el('button', {
            type: 'button', className: 'ntv-choice', onclick: async () => {
                const buttons = [...dialog.querySelectorAll('.ntv-choice')];
                buttons.forEach(button => { button.disabled = true; });
                try { await start(status, () => day24 === dialog); } catch (error) {
                    status.textContent = error?.status === 404 ? 'Esta serie no tiene episodios que se puedan reproducir.'
                        : error?.status === 403 ? 'Tu usuario no tiene permiso para esto.' : 'No se pudo empezar. Inténtalo otra vez.';
                }
                buttons.forEach(button => { button.disabled = false; });
            }
        }, icon(name), el('span', {}, el('b', {}, title), el('small', {}, text)));
        const post = kind => ApiClient.ajax({ type: 'POST', url: ApiClient.getUrl(`NostalgiaTV/Series/${series.Id}/${kind}`), dataType: 'json' });
        const mayOpen = user?.Policy?.IsAdministrator || (user?.Policy?.EnableLiveTvAccess && user.Policy.EnableLiveTvManagement);
        const dialog = day24 = el('dialog', {
            id: 'ntvDay', 'aria-labelledby': 'ntvDayTitle',
            oncancel: closeDay,
            onclick: event => { if (event.target === dialog) closeDay(); }
        },
            el('header', {}, el('h2', { id: 'ntvDayTitle' }, `24 horas de ${series.Name}`),
                el('button', { type: 'button', title: 'Cerrar (Esc)', 'aria-label': 'Cerrar', onclick: closeDay }, icon('close'))),
            choice('shuffle', 'Cola de episodios', 'Mezclados y sin repetir, solo para ti. Puedes pausar y saltar.', async () => {
                await post('Queue');
                closeDay();
            }),
            mayOpen ? choice('live_tv', 'Canal en vivo', 'Aparece en TV en vivo durante 24 horas, con horarios, para todos y también en Android TV.', async (status, waiting) => {
                status.textContent = 'Preparando el canal…';
                const { Id } = await post('Channel');
                // It can be tuned once Jellyfin has read the channels again.
                for (let attempt = 0; attempt < 60 && waiting(); attempt++) {
                    const now = Date.now();
                    const itemId = (await fetchGuide(now, now + MINUTE)).find(row => row.Id === Id)?.ItemId;
                    if (itemId) {
                        await playChannel(itemId);
                        closeDay();
                        return;
                    }
                    await new Promise(resolve => setTimeout(resolve, 1000));
                }
                status.textContent = 'El canal ya está creado. Aparecerá en TV en vivo cuando Jellyfin termine de actualizar la guía.';
            }) : null,
            status);
        document.body.append(dialog);
        dialog.showModal();
        dialog.querySelector('.ntv-choice').focus();
    }

    function closeDay() {
        // Closing gives the focus back. Its own event for that arrives too late.
        const dialog = day24;
        day24 = null;
        dialog?.close();
        dialog?.remove();
    }

    /** The keys belong to the dialog: up and down change button, so that remotes work. */
    function onDayKey(event) {
        event.stopImmediatePropagation();
        if (event.key === 'GoBack' || event.key === 'Backspace' || [461, 10009].includes(event.keyCode)) {
            event.preventDefault();
            closeDay();
        } else if (event.key === 'ArrowUp' || event.key === 'ArrowDown') {
            event.preventDefault();
            const buttons = [...day24.querySelectorAll('button:enabled')];
            const next = buttons.indexOf(document.activeElement) + (event.key === 'ArrowUp' ? -1 : 1);
            buttons[Math.min(Math.max(next, 0), buttons.length - 1)]?.focus();
        }
    }

    document.head.append(el('style', {}, style));
    window.addEventListener('keydown', onKey, true);
    // Choosing anything outside closes what is open, and does nothing else: the player pauses as soon as the pointer goes down.
    ['pointerdown', 'click'].forEach(name => window.addEventListener(name, event => {
        const open = panel || crtPanel;
        if (!open || open.contains(event.target) || !event.isTrusted) return;
        event.stopImmediatePropagation();
        if (name !== 'click') return;
        event.preventDefault();
        if (panel) close(); else closeCrt();
    }, true));
    // Also happens when the zoom changes or the window goes to another screen.
    window.addEventListener('resize', () => {
        if (document.querySelector('#ntvCrt')) drawCrt();
        drawLogo();
    });
    // Not every page announces that it is hidden, but all announce that they are shown.
    ['viewhide', 'viewshow'].forEach(name => document.addEventListener(name, () => { close(); closeCrt(); closeDay(); showStation(null); }));
    document.addEventListener('viewshow', event => {
        if (event.target.id === 'videoOsdPage') offerInPlayer(event.target);
        if (event.target.id === 'itemDetailPage') offerOnSeries(event.target);
    });
    // The next video of a queue does not show the page again. Its shape is known now; what it is, once the player has reported it.
    let nextVideo;
    document.addEventListener('loadedmetadata', event => {
        if (!event.target.closest?.('.videoPlayerContainer')) return;
        if (document.querySelector('#ntvCrt')) drawCrt();
        clearTimeout(nextVideo);
        nextVideo = setTimeout(() => {
            const page = document.querySelector('#videoOsdPage:not(.hide)');
            if (page) offerInPlayer(page);
        }, 3000);
    }, true);
    document.addEventListener('playing', event => {
        // The video of the previous channel may still report something.
        if (!zapTo || !event.target.closest?.('.videoPlayerContainer') || event.target.currentSrc === leaving) return;
        // The server takes several seconds to know it.
        setTuned(zapTo, lineup);
        showStation(zapTo);
        hideSnow();
        endZap(2500);
    }, true);
    window.NostalgiaTV = { openGuide: open };
})();
