// What these channels add to the player: the schedule, drawn while the channel keeps playing behind it, and the CRT look.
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
        #ntvGuide, #ntvCrtPanel { animation: ntv-in .22s cubic-bezier(.2, .8, .2, 1); }
        @keyframes ntv-in { from { opacity: 0; transform: translateY(1.2em); } }
        #ntvGuide .material-icons, #ntvCrtPanel .material-icons { font-size: 1.4em; line-height: 1; }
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
        #ntvGuide .ntv-chip:hover, #ntvCrtPanel button:hover { border-color: #a29e91; }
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
        #ntvCrtPanel { position: fixed; right: 1.4em; bottom: 8em; z-index: 99999; width: 19em; max-width: calc(100vw - 2.8em); box-sizing: border-box;
            display: flex; flex-direction: column; gap: .8em; padding: 1.1em; border: 1px solid #55534a; border-radius: .8em; color: #ece8dc; background: #171715;
            box-shadow: 0 12px 32px rgba(0, 0, 0, .5); cursor: default !important; }
        #ntvCrtPanel header, #ntvCrtPanel .ntv-looks { display: flex; align-items: center; gap: .4em; }
        #ntvCrtPanel header h2 { flex: 1; margin: 0; font-size: 1.15em; }
        #ntvCrtPanel header button { display: grid; place-items: center; width: 2.5em; height: 2.5em; padding: 0; border-radius: 50%; }
        #ntvCrtPanel .ntv-looks button { flex: 1; }
        #ntvCrtPanel button[aria-pressed=true] { background: #ffb547; border-color: #ffb547; color: #1a1206; }
        #ntvCrtPanel label { min-height: 1.8em; cursor: pointer !important; }
        #ntvCrtPanel .ntv-range > span { display: flex; justify-content: space-between; font-variant-numeric: tabular-nums; }
        #ntvCrtPanel label { display: flex; justify-content: space-between; align-items: center; gap: 1em; }
        #ntvCrtPanel label.ntv-range { flex-direction: column; align-items: stretch; gap: .3em; }
        #ntvCrtPanel button { padding: .5em 1em; border: 1px solid #55534a; border-radius: 2em; font: inherit; color: inherit; background: #2a2a25; cursor: pointer !important; }
        #ntvCrtPanel input { accent-color: #ffb547; cursor: pointer !important; }
        #ntvCrtPanel input[type=checkbox] { width: 1.2em; height: 1.2em; }
        #ntvCrtPanel :focus-visible { outline: 3px solid #fff; outline-offset: 2px; }
        #ntvCrtPanel :disabled { opacity: .4; }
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
            #ntvCrtPanel { right: 1em; bottom: 1em; left: 1em; width: auto; max-width: none; gap: .4em; padding: .8em 1em; }
            #ntvCrtPanel label { min-height: 2.5em; }
        }
        @media (max-height: 32em) {
            #ntvGuide { max-height: 92vh; padding-top: 1em; background: rgba(16, 16, 14, .94); }
            #ntvGuide .ntv-info { height: 5em; }
            #ntvGuide .ntv-info p, #ntvGuide .ntv-info img { display: none; }
            #ntvGuide .ntv-close { top: .8em; }
            #ntvCrtPanel { bottom: 1em; max-height: calc(100vh - 2em); overflow: auto; }
        }
        @media (prefers-reduced-motion: reduce) {
            #ntvGuide, #ntvCrtPanel, #ntvCrt.ntv-animated::before { animation: none; }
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
    const hour = value => new Date(value).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    // Without "a. m.", which does not fit in the blocks.
    const shortHour = value => new Intl.DateTimeFormat([], { hour: 'numeric', minute: '2-digit' }).formatToParts(new Date(value))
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

    async function tune(channel) {
        if (!channel.ItemId || channel.ItemId === playing) {
            close();
            return;
        }
        try {
            const session = await ownSession();
            await ApiClient.ajax({ type: 'POST', url: ApiClient.getUrl(`Sessions/${session.Id}/Playing`, { playCommand: 'PlayNow', itemIds: channel.ItemId }) });
            close();
        } catch {
            if (panel) describe(el('h2', {}, 'No se pudo cambiar de canal'), el('p', {}, 'Inténtalo otra vez, o elige el canal en TV en vivo.'));
        }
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

    function channelName(channel) {
        const logo = channel.ItemId
            ? el('img', { alt: '', onerror: event => event.target.remove(), src: ApiClient.getUrl(`Items/${channel.ItemId}/Images/Primary`, { maxHeight: 80 }) })
            : null;
        return el('button', { type: 'button', className: 'ntv-name' + (channel.ItemId === playing ? ' ntv-watching' : ''), title: 'Ver este canal', onfocus: () => showChannel(channel), onmouseenter: () => showChannel(channel), onclick: () => tune(channel) },
            el('b', {}, String(channel.Number)), logo, el('span', {}, channel.Name));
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
        if (crtPanel) {
            onCrtKey(event);
            return;
        }
        if (!panel) {
            const plainKey = !event.ctrlKey && !event.metaKey && !event.altKey && !event.target.closest?.('input, textarea, select');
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

    // The look of old tube televisions. Each browser remembers its own.
    const CRT_KEY = 'ntv.crt';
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
    try {
        const stored = JSON.parse(localStorage.getItem(CRT_KEY)) || {};
        Object.keys(crt).forEach(key => { if (typeof stored[key] === typeof crt[key]) crt[key] = stored[key]; });
        crt.density = Math.min(crt.density, MAX_DENSITY);
    } catch { /* Nothing usable was stored. */ }

    function drawCrt() {
        const picture = document.querySelector('.videoPlayerContainer');
        document.querySelector('#ntvCrt')?.remove();
        document.querySelector('.btnNostalgiaCrt')?.setAttribute('aria-pressed', String(crt.enabled));
        if (!picture || !crt.enabled) return;
        const layer = el('div', { id: 'ntvCrt', 'aria-hidden': 'true' });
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
        try { localStorage.setItem(CRT_KEY, JSON.stringify(crt)); } catch { /* Private mode: only for this visit. */ }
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
            closeCrt();
            return;
        }
        const toggle = (name, text) => el('label', {}, text, el('input', { type: 'checkbox', name, onchange: event => setCrt({ [name]: event.target.checked }) }));
        const range = (name, text, min, max) => el('label', { className: 'ntv-range' }, el('span', {}, text, el('span', {})),
            el('input', { type: 'range', name, min, max, oninput: event => setCrt({ [name]: event.target.valueAsNumber }) }));
        crtPanel = el('section', { id: 'ntvCrtPanel', role: 'dialog', 'aria-label': 'Imagen CRT' },
            el('header', {}, el('h2', {}, 'Imagen CRT'),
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
        crtPanel.remove();
        crtPanel = null;
        document.querySelector('.btnNostalgiaCrt')?.focus({ preventScroll: true });
    }

    /** Up and down change control, so that remotes work; left and right are left to the sliders. */
    function onCrtKey(event) {
        if (event.key === 'Escape' || event.key === 'GoBack' || event.key === 'Backspace' || [461, 10009].includes(event.keyCode)) {
            event.preventDefault();
            closeCrt();
        } else if (event.key === 'ArrowUp' || event.key === 'ArrowDown') {
            event.preventDefault();
            // The looks are one row: up and down enter it and leave it.
            const controls = [...crtPanel.querySelectorAll('input:enabled, header button, .ntv-looks button:first-child')];
            const here = document.activeElement.closest('.ntv-looks')?.firstElementChild || document.activeElement;
            const next = controls.indexOf(here) + (event.key === 'ArrowUp' ? -1 : 1);
            controls[Math.min(Math.max(next, 0), controls.length - 1)].focus();
        } else if ((event.key === 'ArrowLeft' || event.key === 'ArrowRight') && document.activeElement.closest('.ntv-looks')) {
            event.preventDefault();
            document.activeElement[event.key === 'ArrowLeft' ? 'previousElementSibling' : 'nextElementSibling']?.focus();
        }
        event.stopImmediatePropagation();
    }

    /** Adds the buttons and the CRT look to the player, only while it shows one of these channels. */
    async function offerInPlayer(page) {
        for (let attempt = 0; attempt < 15 && page.isConnected && !page.classList.contains('hide'); attempt++) {
            try {
                const item = (await ownSession())?.NowPlayingItem;
                if (item) {
                    const existing = page.querySelector('.btnNostalgiaGuide');
                    // Films and episodes are no channel: the schedule is not even asked for.
                    const now = Date.now();
                    const rows = item.Type === 'TvChannel' ? await fetchGuide(now, now + MINUTE) : [];
                    const channel = rows.find(row => row.ItemId === item.Id);
                    if (!channel) {
                        existing?.remove();
                        page.querySelector('.btnNostalgiaCrt')?.remove();
                        document.querySelector('#ntvCrt')?.remove();
                        return;
                    }
                    if (!existing) {
                        page.querySelector('.osdTimeText')?.after(
                            channel.CrtInVideo ? '' : el('button', {
                                type: 'button', className: 'btnNostalgiaCrt autoSize paper-icon-button-light', title: 'Imagen CRT', 'aria-label': 'Imagen CRT', onclick: toggleCrtPanel
                            }, 'CRT'),
                            el('button', {
                                type: 'button', className: 'btnNostalgiaGuide autoSize paper-icon-button-light', title: 'Horarios (G)', 'aria-label': 'Horarios', onclick: open
                            }, el('span', { className: 'xlargePaperIconButton material-icons calendar_view_day', 'aria-hidden': 'true' })));
                    }
                    if (!channel.CrtInVideo) drawCrt();
                    return;
                }
            } catch (error) {
                // No access to Live TV: asking again does not help. Anything else may be ready in a moment.
                if ([401, 403].includes(error?.status)) return;
            }
            await new Promise(resolve => setTimeout(resolve, 1000));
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
    window.addEventListener('resize', () => { if (document.querySelector('#ntvCrt')) drawCrt(); });
    // Not every page announces that it is hidden, but all announce that they are shown.
    ['viewhide', 'viewshow'].forEach(name => document.addEventListener(name, () => { close(); closeCrt(); }));
    document.addEventListener('viewshow', event => { if (event.target.id === 'videoOsdPage') offerInPlayer(event.target); });
    window.NostalgiaTV = { openGuide: open };
})();
