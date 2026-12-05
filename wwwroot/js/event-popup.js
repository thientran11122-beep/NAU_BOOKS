(() => {
    if (window.location.pathname !== "/") return;

    const popup = document.querySelector("[data-event-popup]");
    if (!popup) return;

    const key = popup.dataset.sessionKey;
    const backdrop = popup.querySelector("[data-popup-backdrop]");
    const closeButton = popup.querySelector("[data-popup-close]");
    const links = Array.from(popup.querySelectorAll("a[href]"));
    let previouslyFocused = null;
    let wasDismissed = false;

    try {
        wasDismissed = window.sessionStorage.getItem(key) === "closed";
    } catch (error) {
        console.warn("Event popup session storage is unavailable.", error);
    }

    const dismiss = (saveState = true) => {
        popup.classList.remove("event-popup--visible");
        document.body.classList.remove("event-popup-open");
        if (saveState) {
            try {
                window.sessionStorage.setItem(key, "closed");
            } catch (error) {
                console.warn("Could not save event popup dismissal.", error);
            }
        }
        window.setTimeout(() => {
            popup.hidden = true;
        }, 240);
        if (previouslyFocused instanceof HTMLElement) {
            previouslyFocused.focus();
        }
    };

    if (wasDismissed) return;

    const open = () => {
        previouslyFocused = document.activeElement;
        popup.hidden = false;
        document.body.classList.add("event-popup-open");
        window.requestAnimationFrame(() => {
            popup.classList.add("event-popup--visible");
            closeButton?.focus();
        });
    };

    closeButton?.addEventListener("click", () => dismiss());
    backdrop?.addEventListener("click", event => {
        if (event.target === backdrop) dismiss();
    });

    popup.addEventListener("click", event => {
        if (event.target.closest("a[href]")) {
            try {
                window.sessionStorage.setItem(key, "closed");
            } catch (error) {
                console.warn("Could not save event popup dismissal.", error);
            }
        }
    });

    popup.addEventListener("keydown", event => {
        if (event.key === "Escape") {
            dismiss();
            return;
        }

        if (event.key === "Tab") {
            const focusable = [closeButton, ...links].filter(
                element => element instanceof HTMLElement);
            if (focusable.length === 0) return;
            const first = focusable[0];
            const last = focusable[focusable.length - 1];
            if (event.shiftKey && document.activeElement === first) {
                event.preventDefault();
                last.focus();
            } else if (!event.shiftKey && document.activeElement === last) {
                event.preventDefault();
                first.focus();
            }
        }
    });

    const schedulePopup = () => window.setTimeout(open, 5000);
    if (document.readyState === "complete") {
        schedulePopup();
    } else {
        window.addEventListener("load", schedulePopup, { once: true });
    }
})();
