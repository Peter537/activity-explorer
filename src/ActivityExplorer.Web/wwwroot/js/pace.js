// Remember the list position only for a return from an activity in this tab.
window.paceLibrary = (() => {
    let returning;
    const narrow = matchMedia("(max-width: 1040px)");
    let resize;
    document.addEventListener("click", event => {
        const jump = event.target.closest(".section-links a[href*='#']");
        if (jump && !event.defaultPrevented && !event.ctrlKey && !event.metaKey && !event.shiftKey && !event.altKey &&
            event.button === 0 && jump.pathname === location.pathname && jump.search === location.search) {
            document.getElementById(jump.hash.slice(1))?.focus({ preventScroll: true });
        }
        const link = event.target.closest(".library-layout a[href^='/activities/']");
        if (link && !event.ctrlKey && !event.metaKey && !event.shiftKey && event.button === 0) {
            returning = { url: location.href, top: window.scrollY, id: link.pathname.split('/').pop() };
        }
    });
    return {
        stepGoal(track, step) {
            const goals = Array.from(track.children);
            const left = track.getBoundingClientRect().left;
            const index = goals.findIndex(goal => goal.getBoundingClientRect().left >= left - 2);
            const next = goals[(index + step + goals.length) % goals.length];
            if (next) track.scrollBy({ left: next.getBoundingClientRect().left - left });
        },
        restore() {
            const saved = returning;
            returning = null;
            if (saved?.url !== location.href) return null;
            const row = document.getElementById("row-" + saved.id);
            if (!row) return null;
            requestAnimationFrame(() => {
                if (!row.isConnected) return;
                window.scrollTo(0, saved.top);
                row.querySelector(".activity-row")?.focus({ preventScroll: true });
            });
            return saved.id;
        },
        observeLayout(reference) {
            if (resize) narrow.removeEventListener("change", resize);
            resize = event => reference.invokeMethodAsync("LayoutChanged", !event.matches);
            narrow.addEventListener("change", resize);
            return !narrow.matches;
        },
        disconnect() {
            if (resize) narrow.removeEventListener("change", resize);
            resize = null;
        },
        close: dialog => { if (dialog?.open) dialog.close(); },
        open: dialog => { if (dialog?.isConnected && !dialog.open) dialog.showModal(); }
    };
})();
