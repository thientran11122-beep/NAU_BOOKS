(() => {
    const countdowns = [...document.querySelectorAll("[data-flash-countdown]")];
    const nowAtLoad = Date.now();
    const monotonicAtLoad = performance.now();

    const updateCountdowns = () => {
        const now = nowAtLoad + (performance.now() - monotonicAtLoad);
        for (const element of countdowns) {
            const startsAt = Date.parse(element.dataset.startAt);
            const endsAt = Date.parse(element.dataset.endAt);
            const serverNow = Date.parse(element.dataset.serverNow);
            const elapsed = now - nowAtLoad;
            const adjustedNow = serverNow + elapsed;
            const label = element.querySelector("[data-countdown-label]");
            const value = element.querySelector("[data-countdown-value]");

            if (![startsAt, endsAt, serverNow].every(Number.isFinite)) {
                label.textContent = "Không xác định thời gian";
                value.textContent = "--:--:--";
                continue;
            }

            const target = adjustedNow < startsAt
                ? startsAt
                : adjustedNow < endsAt
                    ? endsAt
                    : null;

            if (target === null) {
                label.textContent = "Flash Sale đã kết thúc";
                value.textContent = "00:00:00";
                continue;
            }

            const totalSeconds = Math.max(0, Math.floor((target - adjustedNow) / 1000));
            const hours = String(Math.floor(totalSeconds / 3600)).padStart(2, "0");
            const minutes = String(Math.floor((totalSeconds % 3600) / 60)).padStart(2, "0");
            const seconds = String(totalSeconds % 60).padStart(2, "0");
            label.textContent = adjustedNow < startsAt ? "Bắt đầu sau" : "Kết thúc sau";
            value.textContent = `${hours}:${minutes}:${seconds}`;
        }
    };

    if (countdowns.length > 0) {
        updateCountdowns();
        const timer = window.setInterval(updateCountdowns, 1000);
        window.addEventListener("pagehide", () => window.clearInterval(timer), { once: true });
    }

    for (const carousel of document.querySelectorAll("[data-flash-carousel]")) {
        const track = carousel.querySelector("[data-flash-track]");
        const previous = carousel.querySelector("[data-flash-previous]");
        const next = carousel.querySelector("[data-flash-next]");
        if (!track || !previous || !next) continue;

        const updateControls = () => {
            const hasOverflow = track.scrollWidth > track.clientWidth + 2;
            previous.disabled = !hasOverflow || track.scrollLeft <= 1;
            next.disabled = !hasOverflow ||
                track.scrollLeft + track.clientWidth >= track.scrollWidth - 1;
        };

        previous.addEventListener("click", () => {
            track.scrollBy({ left: -track.clientWidth * .8, behavior: "smooth" });
        });
        next.addEventListener("click", () => {
            track.scrollBy({ left: track.clientWidth * .8, behavior: "smooth" });
        });
        track.addEventListener("scroll", updateControls, { passive: true });
        window.addEventListener("resize", updateControls);
        updateControls();
    }
})();
