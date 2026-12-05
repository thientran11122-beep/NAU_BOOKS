(() => {
    const loadingIndicator = document.querySelector("[data-page-loading]");
    const pageContent = document.querySelector(".nau-page-content");
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

    if (!loadingIndicator) return;

    let loadingTimer;

    function showLoadingAfterDelay() {
        if (loadingTimer || loadingIndicator.classList.contains("is-visible")) return;

        loadingTimer = window.setTimeout(() => {
            loadingTimer = undefined;
            loadingIndicator.classList.add("is-visible");
        }, 160);
    }

    function scheduleForUnpreventedNavigation(event) {
        window.setTimeout(() => {
            if (!event.defaultPrevented) showLoadingAfterDelay();
        }, 0);
    }

    document.addEventListener("click", event => {
        if (event.defaultPrevented ||
            event.button !== 0 ||
            event.metaKey ||
            event.ctrlKey ||
            event.shiftKey ||
            event.altKey ||
            !(event.target instanceof Element)) {
            return;
        }

        const link = event.target.closest("a[href]");
        if (!link ||
            link.hasAttribute("download") ||
            link.hasAttribute("data-no-page-loading") ||
            link.hasAttribute("data-bs-toggle") ||
            (link.target && link.target !== "_self")) {
            return;
        }

        const destination = new URL(link.href, window.location.href);
        if (destination.origin !== window.location.origin ||
            (destination.pathname === window.location.pathname &&
                destination.search === window.location.search)) {
            return;
        }

        scheduleForUnpreventedNavigation(event);
    });

    document.addEventListener("submit", event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) ||
            form.hasAttribute("data-no-page-loading") ||
            (form.target && form.target !== "_self") ||
            (event.submitter?.formTarget && event.submitter.formTarget !== "_self") ||
            form.method.toLowerCase() === "dialog") {
            return;
        }

        const destination = new URL(form.action, window.location.href);
        if (destination.origin === window.location.origin) {
            scheduleForUnpreventedNavigation(event);
        }
    });

    window.addEventListener("pageshow", event => {
        window.clearTimeout(loadingTimer);
        loadingTimer = undefined;
        loadingIndicator.classList.remove("is-visible");

        if (!event.persisted || reducedMotion.matches || !pageContent) return;

        pageContent.classList.add("nau-page-content--motion-reset");
        void pageContent.offsetWidth;
        pageContent.classList.remove("nau-page-content--motion-reset");
    });
})();
