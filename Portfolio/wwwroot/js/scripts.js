// Theme preference: dark is the portfolio default and the choice persists locally.
const PortfolioThemeStorageKey = "portfolio-theme";
function portfolioApplyTheme(theme) {
    const nextTheme = theme === "light" ? "light" : "dark";
    document.documentElement.dataset.theme = nextTheme;
    try { localStorage.setItem(PortfolioThemeStorageKey, nextTheme); } catch { }
}
function portfolioGetTheme() {
    try {
        const saved = localStorage.getItem(PortfolioThemeStorageKey);
        if (saved === "light" || saved === "dark") return saved;
    } catch { }
    return "dark";
}
window.PortfolioTheme = {
    get: portfolioGetTheme,
    set(theme) { portfolioApplyTheme(theme); }
};
portfolioApplyTheme(portfolioGetTheme());

// Smooth-scroll into view by element id. Called from AnchorNavigation and NavMenu.
// The live feeds add a section a moment later, so the target is followed until the visitor
// does something, or for 15 seconds, which is longer than the feeds can take.
let _followedId = null;
let _followedUntil = 0;
function portfolioFollow(id) {
    _followedId = id;
    _followedUntil = performance.now() + 15000;
}
function BlazorScrollToId(id) {
    portfolioFollow(id);
    portfolioScrollToFollowed();
}
function portfolioScrollToFollowed() {
    if (_followedId === null || performance.now() > _followedUntil) return;
    const element = document.getElementById(_followedId);
    if (element instanceof HTMLElement) {
        const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        element.scrollIntoView({ behavior: reduce ? 'auto' : 'smooth', block: 'start', inline: 'nearest' });
    }
}
for (const name of ['wheel', 'touchmove', 'pointerdown', 'keydown', 'popstate']) {
    window.addEventListener(name, () => { _followedId = null; }, { capture: true, passive: true });
}
// Blazor scrolls to links within the page by itself, so only the following is needed there.
window.addEventListener('click', (e) => {
    const link = e.target instanceof Element ? e.target.closest('a[href*="/#"]') : null;
    if (link && link.origin === location.origin && !e.ctrlKey && !e.metaKey && !e.shiftKey) portfolioFollow(link.hash.slice(1));
}, { capture: true });
new ResizeObserver(portfolioScrollToFollowed).observe(document.body);

// Marks the current section in the menu. dotnetRef must expose `SetActiveSection(string)`.
let _stopSectionSpy = null;
function PortfolioObserveSections(dotnetRef, ids) {
    PortfolioDisposeObservers();
    const listeners = new AbortController();
    let observer = null;
    // Wait a moment, so sections that are being added right now are found too.
    const timer = setTimeout(() => {
        const els = ids.map((id) => document.getElementById(id)).filter(Boolean);
        if (els.length === 0) return;
        const atEnd = () => window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 4;
        const mark = (id) => dotnetRef.invokeMethodAsync('SetActiveSection', id);
        observer = new IntersectionObserver((entries) => {
            for (const e of entries) if (e.isIntersecting && !atEnd()) mark(e.target.id);
        }, { rootMargin: '-30% 0px -60% 0px', threshold: 0 });
        els.forEach((el) => observer.observe(el));
        // The last section is too short to ever reach the middle of the screen.
        let wasAtEnd = false;
        window.addEventListener('scroll', () => {
            const end = atEnd();
            if (end === wasAtEnd) return;
            wasAtEnd = end;
            if (end) mark(els[els.length - 1].id);
            else els.forEach((el) => { observer.unobserve(el); observer.observe(el); });
        }, { passive: true, signal: listeners.signal });
    }, 0);
    _stopSectionSpy = () => { clearTimeout(timer); observer?.disconnect(); listeners.abort(); };
}

function PortfolioDisposeObservers() {
    _stopSectionSpy?.();
    _stopSectionSpy = null;
}

// Move keyboard focus to the selected project tab after Razor changes selection.
function PortfolioFocusProject(index) {
    const option = document.querySelector(`.project-option[data-project-index="${index}"]`);
    if (option instanceof HTMLElement) option.focus();
}

// On phones the games are stacked, so closing the one above can push the new one off the top.
function PortfolioRevealProject(index) {
    const option = document.querySelector(`.project-option[data-project-index="${index}"]`);
    const shelf = option?.closest('.shelf');
    if (!shelf || getComputedStyle(shelf).flexDirection !== 'column') return;
    if (option.getBoundingClientRect().top < 76) option.scrollIntoView({ behavior: 'auto', block: 'start' });
}

// Prevent page scrolling only for navigation keys handled by the project selector.
function PortfolioBindProjectKeys() {
    const selector = document.querySelector('.project-selector');
    if (!(selector instanceof HTMLElement) || selector.dataset.projectKeysBound === 'true') return;
    selector.dataset.projectKeysBound = 'true';
    selector.addEventListener('keydown', (event) => {
        if (event.key === 'ArrowUp' || event.key === 'ArrowLeft'
            || event.key === 'ArrowDown' || event.key === 'ArrowRight'
            || event.key === 'Home' || event.key === 'End') {
            event.preventDefault();
        }
    });
}

// Closes the mobile menu when the viewport widens past 1060px or Esc is pressed.
window.PortfolioDrawer = {
    bind(dotNetRef, toggleElement) {
        const onResize = () => {
            if (window.innerWidth > 1060) {
                const drawer = document.querySelector('.menu.open');
                if (drawer) dotNetRef.invokeMethodAsync('CloseDrawerFromJs');
            }
        };
        const onKey = (e) => {
            if (e.key !== 'Escape' || window.innerWidth > 1060) return;
            const drawer = document.querySelector('.menu.open');
            if (drawer) {
                dotNetRef.invokeMethodAsync('CloseDrawerFromJs');
                if (toggleElement) toggleElement.focus();
            }
        };
        window.addEventListener('resize', onResize);
        window.addEventListener('keydown', onKey);
        window.PortfolioDrawer._cleanup = () => {
            window.removeEventListener('resize', onResize);
            window.removeEventListener('keydown', onKey);
        };
    },
    unbind() {
        window.PortfolioDrawer._cleanup?.();
        window.PortfolioDrawer._cleanup = null;
    },
    focusToggle() {
        if (window.innerWidth <= 1060) {
            const toggle = document.querySelector('.menu-toggle');
            if (toggle instanceof HTMLElement) toggle.focus();
        }
    }
};

// The fencing toy: C# (Services/FencerSim.cs) decides where everyone is, this only draws it.
window.PortfolioFencer = (() => {
    let stopCurrent = null;

    const palettes = {
        light: {
            rooms: [['#8ed0e6', '#e2412b', 'rgba(255,255,255,.38)'], ['#f3a59a', '#137a78', 'rgba(255,255,255,.38)']],
            text: '#241a3d', legs: '#241a3d', legsBack: '#160f28', belt: '#e2412b', mask: '#241a3d'
        },
        dark: {
            rooms: [['#16365a', '#a83220', 'rgba(255,205,110,.5)'], ['#4a1f45', '#0f5c5b', 'rgba(255,205,110,.3)']],
            text: '#fbf0d9', legs: '#a99bd6', legsBack: '#7768a8', belt: '#ff6a50', mask: '#120b22'
        }
    };

    function drawFencer(c, x, y, scale, pose, colours) {
        const l = pose.lunge;
        const stride = Math.sin(pose.x * 70) * Math.min(1, Math.abs(pose.velocity) * 4) * (1 - l);
        const front = 25 + l * 22 + stride * 6, back = -24 - l * 8 - stride * 6;
        const hip = [l * 8, -46 + l * 10], shoulder = [4 + l * 15, -79 + l * 9], hand = [25 + l * 24, -66 - l * 8];
        const line = (width, colour, ...points) => {
            c.beginPath();
            points.forEach((p, i) => i ? c.lineTo(...p) : c.moveTo(...p));
            c.lineWidth = width;
            c.strokeStyle = colour;
            c.stroke();
        };
        c.save();
        c.translate(x, y);
        c.scale(scale, scale);
        c.lineCap = c.lineJoin = 'round';
        line(11, colours.legsBack, hip, [-17 - l * 4, -25], [back, -3], [back - 7, -2]);
        line(12, colours.legs, hip, [20 + l * 19, -29 + l * 3], [front, -3], [front + 9, -2]);
        // jacket and belt
        c.beginPath();
        c.moveTo(shoulder[0] - 9, shoulder[1] - 2);
        c.quadraticCurveTo(shoulder[0] + 3, shoulder[1] - 8, shoulder[0] + 10, shoulder[1] + 2);
        c.lineTo(hip[0] + 9, hip[1] - 4);
        c.lineTo(hip[0] + 14, hip[1] + 10);
        c.lineTo(hip[0] - 13, hip[1] + 10);
        c.lineTo(hip[0] - 8, hip[1] - 4);
        c.closePath();
        c.fillStyle = c.strokeStyle = '#fffaf0';
        c.lineWidth = 4;
        c.fill();
        c.stroke();
        c.fillStyle = colours.belt;
        c.fillRect(hip[0] - 9, hip[1] - 6, 19, 4);
        // sword and arm
        line(4, '#fff', [hand[0] - 7, hand[1] + 4], [hand[0] + 48, hand[1] - 26 + l * 22]);
        line(4, colours.belt, [hand[0] + 1, hand[1] - 8], [hand[0] + 7, hand[1] + 4]);
        line(9, '#e6dccb', shoulder, [14 + l * 22, -63], hand);
        // mask
        c.beginPath();
        c.ellipse(shoulder[0] + 4, shoulder[1] - 16, 8.5, 10.5, 0, 0, 7);
        c.fillStyle = colours.mask;
        c.fill();
        c.beginPath();
        c.arc(shoulder[0] + 2, shoulder[1] - 16, 9, 1.9, 4.6);
        c.strokeStyle = '#fffaf0';
        c.lineWidth = 5;
        c.stroke();
        c.restore();
    }

    function draw(canvas, frame) {
        const w = canvas.clientWidth, h = canvas.clientHeight;
        if (!w || !h) return;
        const ratio = Math.min(2, window.devicePixelRatio || 1);
        if (canvas.width !== Math.round(w * ratio) || canvas.height !== Math.round(h * ratio)) {
            canvas.width = Math.round(w * ratio);
            canvas.height = Math.round(h * ratio);
        }
        const c = canvas.getContext('2d');
        c.setTransform(ratio, 0, 0, ratio, 0, 0);
        c.clearRect(0, 0, w, h);
        const colours = palettes[document.documentElement.dataset.theme] || palettes.dark;
        const room = h / 2 - 3;
        ['Your screen', 'What the other player sees'].forEach((label, i) => {
            const [wall, floor, arch] = colours.rooms[i];
            const pose = { x: frame[i * 3], lunge: frame[i * 3 + 1], velocity: frame[i * 3 + 2] };
            const y = i * (room + 6), ground = y + room * .9, x = w * (.13 + .74 * pose.x), scale = room / 158;
            c.save();
            c.beginPath();
            c.rect(0, y, w, room);
            c.clip();
            c.fillStyle = wall;
            c.fillRect(0, y, w, room);
            c.fillStyle = arch;
            for (let a = 0; a < 4; a++) {
                const left = w * (.03 + a * .26), width = w * .15;
                c.beginPath();
                c.moveTo(left, y + room);
                c.lineTo(left, y + room * .42);
                c.arc(left + width / 2, y + room * .42, width / 2, Math.PI, 0);
                c.lineTo(left + width, y + room);
                c.fill();
            }
            c.fillStyle = floor;
            c.fillRect(0, y + room * .85, w, room * .15);
            c.fillStyle = 'rgba(36,26,61,.28)';
            c.beginPath();
            c.ellipse(x, ground, 36 * scale, 5 * scale, 0, 0, 7);
            c.fill();
            drawFencer(c, x, ground, scale, pose, colours);
            c.font = `700 ${Math.max(14, w / 36)}px "Hanken Grotesk", sans-serif`;
            c.fillStyle = colours.text;
            c.fillText(label, 14, y + Math.max(24, w / 22));
            c.restore();
        });
    }

    function start(canvas, sim) {
        stop();
        if (!canvas) return;
        const listeners = new AbortController();
        const on = (target, name, run) => target.addEventListener(name, run, { signal: listeners.signal });
        const motion = window.matchMedia('(prefers-reduced-motion: reduce)');
        let request = 0, before = 0;

        const loop = (now) => {
            const dt = Math.max(0, Math.min(.05, (now - before) / 1000));
            before = now;
            draw(canvas, sim.invokeMethod('Frame', now, dt));
            request = requestAnimationFrame(loop);
        };
        const pause = () => { cancelAnimationFrame(request); request = 0; };
        const resume = () => { if (!request) { before = performance.now(); request = requestAnimationFrame(loop); } };

        const moveTo = (e) => {
            const box = canvas.getBoundingClientRect();
            sim.invokeMethod('MoveTo', ((e.clientX - box.left) / box.width - .13) / .74);
        };
        on(canvas, 'pointermove', moveTo);
        on(canvas, 'pointerdown', (e) => { moveTo(e); sim.invokeMethod('Lunge', performance.now()); });
        on(canvas, 'keydown', (e) => {
            const direction = { ArrowLeft: -1, ArrowRight: 1 }[e.key];
            if (direction) sim.invokeMethod('Walk', direction);
            else if (e.key === ' ') { if (!e.repeat) sim.invokeMethod('Lunge', performance.now()); }
            else return;
            e.preventDefault();
        });
        on(canvas, 'keyup', (e) => { if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') sim.invokeMethod('Walk', 0); });
        on(canvas, 'blur', () => sim.invokeMethod('Walk', 0));
        on(motion, 'change', () => sim.invokeMethod('SetCalm', motion.matches));
        sim.invokeMethod('SetCalm', motion.matches);

        // Only run while someone can see it.
        const seen = new IntersectionObserver(([entry]) => entry.isIntersecting ? resume() : pause());
        seen.observe(canvas);

        stopCurrent = () => { pause(); seen.disconnect(); listeners.abort(); };
    }

    function stop() {
        stopCurrent?.();
        stopCurrent = null;
    }

    return { start, stop, showCode(dialog) { dialog?.showModal(); } };
})();
