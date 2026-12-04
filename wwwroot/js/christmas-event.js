(() => {
    const root = document.querySelector("[data-christmas-event]");
    if (!root) return;

    const countdown = root.querySelector("[data-christmas-countdown]");
    if (countdown) {
        const target = Date.parse(countdown.dataset.targetUtc || "");
        const days = countdown.querySelector("[data-countdown-days]");
        const hours = countdown.querySelector("[data-countdown-hours]");
        const minutes = countdown.querySelector("[data-countdown-minutes]");
        const seconds = countdown.querySelector("[data-countdown-seconds]");
        const arrived = countdown.querySelector("[data-countdown-arrived]");
        const units = countdown.querySelector(".christmas-countdown-units");

        if (Number.isFinite(target) && days && hours && minutes && seconds && arrived && units) {
            let intervalId;
            const updateCountdown = () => {
                const remaining = Math.max(0, target - Date.now());
                const totalSeconds = Math.floor(remaining / 1000);
                const values = {
                    days: Math.floor(totalSeconds / 86400),
                    hours: Math.floor((totalSeconds % 86400) / 3600),
                    minutes: Math.floor((totalSeconds % 3600) / 60),
                    seconds: totalSeconds % 60
                };

                days.textContent = String(values.days).padStart(2, "0");
                hours.textContent = String(values.hours).padStart(2, "0");
                minutes.textContent = String(values.minutes).padStart(2, "0");
                seconds.textContent = String(values.seconds).padStart(2, "0");

                const hasArrived = remaining === 0;
                units.hidden = hasArrived;
                arrived.hidden = !hasArrived;
                if (hasArrived && intervalId) {
                    window.clearInterval(intervalId);
                }
            };

            updateCountdown();
            intervalId = window.setInterval(updateCountdown, 1000);
        }
    }

    const categoryButtons = Array.from(root.querySelectorAll("[data-category-filter]"));
    const productCards = Array.from(root.querySelectorAll("[data-product-category]"));
    const emptyMessage = root.querySelector("[data-products-empty]");

    categoryButtons.forEach((button) => {
        button.addEventListener("click", () => {
            const selectedFilter = button.dataset.categoryFilter || "";
            categoryButtons.forEach((item) => {
                item.setAttribute("aria-pressed", String(item === button));
            });

            let visibleCount = 0;
            productCards.forEach((card) => {
                const matches = !selectedFilter ||
                    card.dataset.productCategory === selectedFilter;
                card.hidden = !matches;
                if (matches) visibleCount += 1;
            });

            if (emptyMessage) {
                emptyMessage.hidden = visibleCount > 0;
            }
        });
    });
})();
