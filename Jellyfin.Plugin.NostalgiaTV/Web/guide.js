// What these channels add to the player: the schedule, drawn while the channel keeps playing behind it, and the CRT look.
(() => {
    'use strict';

    const PX_PER_MINUTE = 6;
    const MINUTE = 60_000;
    const DAY = 24 * 60 * MINUTE;
    const DAYS = 7;

    const style = `
        #ntvGuide { position: fixed; inset: auto 0 0 0; height: 62vh; z-index: 99999; display: flex; flex-direction: column; gap: .6em;
            padding: 1.2em 1.4em; box-sizing: border-box; color: #ece8dc; background: linear-gradient(transparent, rgba(16, 16, 14, .93) 12%);
            font-size: 1rem; cursor: default !important; }
        #ntvGuide * { box-sizing: border-box; }
        #ntvGuide button, #ntvGuide input { font: inherit; color: inherit; cursor: pointer !important; }
        #ntvGuide :focus-visible { outline: 3px solid #fff; outline-offset: -3px; }
        #ntvGuide .ntv-info { min-height: 5.2em; text-shadow: 0 1px 3px #000; }
        #ntvGuide .ntv-info small { color: #ffb547; font-weight: 600; }
        #ntvGuide .ntv-info h2 { margin: .1em 0; font-size: 1.6em; }
        #ntvGuide .ntv-info p { margin: 0; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; max-width: 70em; }
        #ntvGuide .ntv-bar { display: flex; flex-wrap: wrap; align-items: center; gap: .4em; }
        #ntvGuide .ntv-bar input { flex: 0 1 14em; min-width: 8em; padding: .45em .9em; border: 1px solid #55534a; border-radius: 2em; background: #1c1c19; cursor: text !important; }
        #ntvGuide .ntv-chip { padding: .45em .9em; border: 1px solid #55534a; border-radius: 2em; background: #1c1c19; }
        #ntvGuide .ntv-chip[aria-pressed=true] { background: #ffb547; border-color: #ffb547; color: #1a1206; }
        #ntvGuide .ntv-space { flex: 1; }
        #ntvGuide .ntv-grid { flex: 1; min-height: 0; overflow: auto; border-radius: .6em; background: #171715; overscroll-behavior: contain; }
        #ntvGuide .ntv-line { display: flex; width: max-content; }
        #ntvGuide .ntv-hours { position: sticky; top: 0; z-index: 3; background: #171715; }
        #ntvGuide .ntv-name { position: sticky; left: 0; z-index: 2; width: 12em; flex: none; display: flex; align-items: center; gap: .6em;
            padding: .3em .8em; border: 0; background: #171715; text-align: left; font-weight: 600; }
        #ntvGuide .ntv-name b { color: #ffb547; font-size: 1.3em; }
        #ntvGuide .ntv-name img { max-width: 3.2em; max-height: 2.4em; object-fit: contain; }
        #ntvGuide .ntv-track { position: relative; flex: none; width: ${DAY / MINUTE * PX_PER_MINUTE}px; height: 3.9em; overflow: hidden; }
        #ntvGuide .ntv-hours .ntv-track { height: 1.9em; }
        #ntvGuide .ntv-hours .ntv-track span { position: absolute; top: .35em; color: #a29e91; font-size: .85em; }
        #ntvGuide .ntv-program { position: absolute; top: .2em; bottom: .2em; padding: .3em .6em; border: 0; border-right: 3px solid #171715; border-radius: .5em;
            background: #2a2a25; text-align: left; overflow: hidden; }
        #ntvGuide .ntv-program span { display: block; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; font-weight: 600; }
        #ntvGuide .ntv-program span + span { font-weight: 400; font-size: .8em; opacity: .8; }
        #ntvGuide .ntv-extra { background: #37335c; }
        #ntvGuide .ntv-past { opacity: .5; }
        #ntvGuide .ntv-now { background: #ffb547; color: #1a1206; }
        #ntvGuide .ntv-dim { opacity: .2; }
        #ntvGuide .ntv-clock { position: absolute; top: 0; bottom: 0; width: 2px; background: #ff4d3d; pointer-events: none; z-index: 1; }
        #ntvGuide .ntv-empty { padding: 2em; text-align: center; }
        #ntvCrt { position: absolute; inset: 0; margin: auto; width: min(100%, 177.78vh); max-height: 100%; aspect-ratio: 16 / 9; overflow: hidden; pointer-events: none; }
        #ntvCrt::before { content: ""; position: absolute; inset: -24px 0; background: repeating-linear-gradient(0deg,
            rgba(0, 0, 0, var(--ntv-dark)) 0 1px, transparent 1px var(--ntv-gap)); }
        #ntvCrt.ntv-vignette::after, #ntvCrt.ntv-curvature::after { content: ""; position: absolute; inset: 0; }
        #ntvCrt.ntv-vignette::after { background: radial-gradient(ellipse at center, transparent 50%, rgba(0, 0, 0, .7) 100%); }
        #ntvCrt.ntv-curvature::after { background: radial-gradient(ellipse at center, transparent 60%, rgba(0, 0, 0, .5) 100%);
            box-shadow: inset 0 0 80px rgba(0, 0, 0, .6), inset 0 0 30px rgba(0, 0, 0, .4); }
        #ntvCrt.ntv-vignette.ntv-curvature::after { background: radial-gradient(ellipse at center, transparent 40%, rgba(0, 0, 0, .8) 100%); }
        #ntvCrt.ntv-animated::before { animation: ntv-roll .6s steps(4) infinite; }
        @keyframes ntv-roll { to { transform: translateY(var(--ntv-gap)); } }
        #ntvCrtPanel { position: fixed; right: 1.4em; bottom: 8em; z-index: 99999; width: 19em; max-width: calc(100vw - 2.8em); box-sizing: border-box;
            display: flex; flex-direction: column; gap: .8em; padding: 1.1em; border: 1px solid #55534a; border-radius: .8em; color: #ece8dc; background: #171715;
            box-shadow: 0 12px 32px rgba(0, 0, 0, .5); cursor: default !important; }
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
            #ntvGuide { height: 75vh; padding: 1em .6em; }
            #ntvGuide .ntv-name { width: 6.5em; font-size: .85em; }
            #ntvGuide .ntv-name img { display: none; }
        }`;

    let panel = null;
    let channels = [];
    let playing = null;
    let day = 0;
    let onlyExtras = false;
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
    // Clicks must not reach the player, where they pause.
    const shield = node => ['click', 'dblclick', 'mousedown', 'mouseup', 'pointerdown', 'pointerup', 'wheel', 'touchstart', 'touchend']
        .forEach(name => node.addEventListener(name, event => event.stopPropagation(), { passive: true }));
    const hour = value => new Date(value).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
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
            if (panel) find('.ntv-info').replaceChildren(el('h2', {}, 'No se pudo cambiar de canal.'));
        }
    }

    async function show(channel, program) {
        const mine = ++request;
        const overview = el('p', {});
        find('.ntv-info').replaceChildren(
            el('small', {}, `${channel.Number} · ${channel.Name} · ${hour(program.start)} a ${hour(program.end)}${onAir(program) ? ' · Al aire' : ''}`),
            el('h2', {}, program.Title),
            el('div', {}, episodeText(program)),
            overview);
        const item = await ApiClient.getItem(ApiClient.getCurrentUserId(), program.ItemId).catch(() => null);
        if (mine === request && item) overview.textContent = item.Overview || '';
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
        find('.ntv-info').replaceChildren(
            el('small', {}, `Canal ${channel.Number}`),
            el('h2', {}, channel.Name),
            el('div', {}, dates.charAt(0).toUpperCase() + dates.slice(1)),
            el('p', { title: channel.History }, channel.History));
    }

    function programBlock(channel, program, from) {
        const left = Math.max(program.start, from);
        const right = Math.min(program.end, from + DAY);
        const block = el('button', {
            type: 'button', className: 'ntv-program' + (isExtra(program) ? ' ntv-extra' : ''),
            title: `${hour(program.start)} ${program.Title}`,
            onfocus: () => show(channel, program),
            onclick: () => { if (onAir(program)) tune(channel); else show(channel, program); }
        }, el('span', {}, program.Title), el('span', {}, `${hour(program.start)} ${episodeText(program)}`));
        block.style.left = `${(left - from) / MINUTE * PX_PER_MINUTE}px`;
        block.style.width = `${(right - left) / MINUTE * PX_PER_MINUTE}px`;
        block.program = program;
        return block;
    }

    function channelName(channel) {
        const logo = channel.ItemId
            ? el('img', { alt: '', onerror: event => event.target.remove(), src: ApiClient.getUrl(`Items/${channel.ItemId}/Images/Primary`, { maxHeight: 80 }) })
            : null;
        return el('button', { type: 'button', className: 'ntv-name', title: 'Ver este canal', onfocus: () => showChannel(channel), onmouseenter: () => showChannel(channel), onclick: () => tune(channel) },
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

    function filter() {
        const plain = text => (text || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
        const text = plain(find('input').value.trim());
        panel.querySelectorAll('.ntv-program').forEach(block => {
            const program = block.program;
            const matches = (!onlyExtras || isExtra(program)) && (!text || plain(program.Title).includes(text) || plain(program.EpisodeTitle).includes(text));
            block.classList.toggle('ntv-dim', !matches);
        });
    }

    /** Starts on the channel being watched; on other days, at eight in the morning. */
    function goToNow() {
        const grid = find('.ntv-grid');
        const rows = [...grid.querySelectorAll('.ntv-line:not(.ntv-hours)')];
        const row = rows[Math.max(0, channels.findIndex(channel => channel.ItemId === playing))];
        row?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
        const time = day === 0 ? Date.now() : dayStart(day) + 8 * 60 * MINUTE;
        grid.scrollLeft = (time - dayStart(day)) / MINUTE * PX_PER_MINUTE - 60;
        [...row?.querySelectorAll('.ntv-program') || []].find(block => block.program.end > time)?.focus({ preventScroll: true });
    }

    async function load(offset) {
        day = offset;
        find('.ntv-days').replaceChildren(...Array.from({ length: DAYS }, (_, index) => chip(dayName(index), () => load(index), index === day)));
        try {
            const [rows, session] = await Promise.all([fetchGuide(dayStart(offset), dayStart(offset) + DAY), ownSession().catch(() => null)]);
            if (!panel || day !== offset) return;
            channels = rows;
            playing = session?.NowPlayingItem?.Id || null;
            draw();
            goToNow();
        } catch {
            if (panel) find('.ntv-grid').replaceChildren(el('div', { className: 'ntv-empty' }, 'No se pudo cargar la programación.'));
        }
    }

    /** Arrow keys walk the grid, so that remotes work too. False leaves the key to the browser. */
    function move(key) {
        const here = document.activeElement;
        const line = here?.closest?.('.ntv-line');
        if (!line) {
            if (key !== 'ArrowDown' || !panel.contains(here)) return false;
            find('.ntv-now, .ntv-program')?.focus();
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
        }, false);
        panel = el('section', { id: 'ntvGuide', role: 'dialog', 'aria-label': 'Horarios' },
            el('div', { className: 'ntv-info' }),
            el('div', { className: 'ntv-bar' },
                el('div', { className: 'ntv-bar ntv-days' }),
                el('input', { type: 'search', placeholder: 'Buscar en los horarios', 'aria-label': 'Buscar en los horarios', oninput: filter }),
                extras,
                el('span', { className: 'ntv-space' }),
                chip('● Ahora', () => load(0)),
                chip('✕ Cerrar', close)),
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
        opener?.focus?.({ preventScroll: true });
    }

    // The look of old tube televisions. Each browser remembers its own.
    const CRT_KEY = 'ntv.crt';
    const crt = { enabled: true, curvature: true, vignette: true, animated: false, intensity: 20, density: 2 };
    let crtPanel = null;
    try {
        const stored = JSON.parse(localStorage.getItem(CRT_KEY)) || {};
        Object.keys(crt).forEach(key => { if (typeof stored[key] === typeof crt[key]) crt[key] = stored[key]; });
    } catch { /* Nothing usable was stored. */ }

    function drawCrt() {
        const picture = document.querySelector('.videoPlayerContainer');
        document.querySelector('#ntvCrt')?.remove();
        document.querySelector('.btnNostalgiaCrt')?.setAttribute('aria-pressed', String(crt.enabled));
        if (!picture || !crt.enabled) return;
        const layer = el('div', { id: 'ntvCrt', 'aria-hidden': 'true' });
        ['curvature', 'vignette', 'animated'].forEach(key => layer.classList.toggle(`ntv-${key}`, crt[key]));
        layer.style.setProperty('--ntv-dark', crt.intensity / 100);
        layer.style.setProperty('--ntv-gap', `${crt.density * 2}px`);
        picture.append(layer);
    }

    function setCrt(key, value) {
        crt[key] = value;
        try { localStorage.setItem(CRT_KEY, JSON.stringify(crt)); } catch { /* Private mode: only for this visit. */ }
        crtPanel?.querySelectorAll('[data-detail]').forEach(input => { input.disabled = !crt.enabled; });
        drawCrt();
    }

    function toggleCrtPanel() {
        if (crtPanel) {
            closeCrt();
            return;
        }
        const toggle = (key, text) => el('label', {}, text, el('input', {
            type: 'checkbox', checked: crt[key], onchange: event => setCrt(key, event.target.checked),
            ...(key === 'enabled' ? {} : { disabled: !crt.enabled, 'data-detail': '' })
        }));
        const range = (key, text, min, max, unit) => {
            const value = el('span', {}, crt[key] + unit);
            return el('label', { className: 'ntv-range' }, el('span', {}, `${text}: `, value), el('input', {
                type: 'range', min, max, value: crt[key], disabled: !crt.enabled, 'data-detail': '',
                oninput: event => { value.textContent = event.target.value + unit; setCrt(key, event.target.valueAsNumber); }
            }));
        };
        crtPanel = el('section', { id: 'ntvCrtPanel', role: 'dialog', 'aria-label': 'Imagen CRT' },
            toggle('enabled', 'Efecto CRT'),
            toggle('curvature', 'Curvatura'),
            toggle('vignette', 'Oscurecer bordes'),
            toggle('animated', 'Animar las líneas'),
            range('intensity', 'Intensidad de las líneas', 0, 100, ' %'),
            range('density', 'Separación de las líneas', 1, 10, ''),
            chip('✕ Cerrar', closeCrt));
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
            const controls = [...crtPanel.querySelectorAll('input:enabled, button')];
            const next = controls.indexOf(document.activeElement) + (event.key === 'ArrowUp' ? -1 : 1);
            controls[Math.min(Math.max(next, 0), controls.length - 1)].focus();
        }
        event.stopImmediatePropagation();
    }

    /** Adds the buttons and the CRT look to the player, only while it shows one of these channels. */
    async function offerInPlayer(page) {
        for (let attempt = 0; attempt < 15 && page.isConnected && !page.classList.contains('hide'); attempt++) {
            try {
                const now = Date.now();
                const [rows, session] = await Promise.all([fetchGuide(now, now + MINUTE), ownSession()]);
                const item = session?.NowPlayingItem;
                if (item) {
                    const existing = page.querySelector('.btnNostalgiaGuide');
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
            } catch { /* Not ready yet, or no access to Live TV. */ }
            await new Promise(resolve => setTimeout(resolve, 1000));
        }
    }

    document.head.append(el('style', {}, style));
    window.addEventListener('keydown', onKey, true);
    // Not every page announces that it is hidden, but all announce that they are shown.
    ['viewhide', 'viewshow'].forEach(name => document.addEventListener(name, () => { close(); closeCrt(); }));
    document.addEventListener('viewshow', event => { if (event.target.id === 'videoOsdPage') offerInPlayer(event.target); });
    window.NostalgiaTV = { openGuide: open };
})();
