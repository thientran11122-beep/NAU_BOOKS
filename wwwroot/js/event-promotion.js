(() => {
    const countdown = document.querySelector("[data-promotion-countdown]");

    if (countdown) {
        const target = Date.parse(countdown.dataset.targetUtc);
        if (Number.isFinite(target)) {
            const units = countdown.querySelector(".holiday-event-countdown__units");
            const notice = countdown.querySelector("[data-countdown-notice]");
            const mode = countdown.dataset.countdownMode;

            const update = () => {
                const remaining = target - Date.now();
                if (remaining <= 0) {
                    if (units) units.hidden = true;
                    if (notice) {
                        notice.hidden = false;
                        notice.textContent = mode === "upcoming"
                            ? countdown.dataset.countdownStarted
                            : countdown.dataset.countdownExpired;
                    }

                    if (mode !== "upcoming") {
                        document.querySelector(".holiday-event-benefits")?.setAttribute("hidden", "");
                        document.querySelector(".holiday-event-products")?.setAttribute("hidden", "");
                        document.querySelector(".holiday-event-vouchers")?.setAttribute("hidden", "");
                        document.querySelector(".holiday-event-bestsellers")?.setAttribute("hidden", "");
                    }
                    return false;
                }

                const totalSeconds = Math.floor(remaining / 1000);
                const values = {
                    days: Math.floor(totalSeconds / 86400),
                    hours: Math.floor((totalSeconds % 86400) / 3600),
                    minutes: Math.floor((totalSeconds % 3600) / 60),
                    seconds: totalSeconds % 60
                };
                Object.entries(values).forEach(([unit, value]) => {
                    const element = countdown.querySelector(`[data-unit="${unit}"]`);
                    if (element) element.textContent = String(value).padStart(2, "0");
                });
                return true;
            };

            if (update()) {
                const timer = window.setInterval(() => {
                    if (!update()) window.clearInterval(timer);
                }, 1000);
            }
        }
    }

    document.addEventListener("click", async event => {
        const button = event.target.closest("[data-copy-voucher]");
        if (!button) return;

        const feedback = button.parentElement.querySelector("[data-copy-feedback]");
        const code = button.dataset.copyVoucher;
        if (!code) return;

        let copied = false;
        try {
            if (navigator.clipboard && window.isSecureContext) {
                await navigator.clipboard.writeText(code);
                copied = true;
            } else {
                copied = copyWithFallback(code);
            }
        } catch {
            copied = copyWithFallback(code);
        }

        if (feedback) {
            feedback.textContent = copied
                ? "Đã sao chép mã."
                : "Không thể sao chép. Vui lòng chọn và sao chép mã thủ công.";
        }
    });

    document.querySelector("[data-show-more-products]")?.addEventListener("click", event => {
        const button = event.currentTarget;
        const products = document.querySelector("[data-event-products]");
        if (!products) return;

        products.querySelectorAll("[hidden]")
            .forEach((product, index) => {
                if (index < 12) product.removeAttribute("hidden");
            });

        if (!products.querySelector("[hidden]")) {
            button.remove();
        }
    });

    function copyWithFallback(value) {
        const field = document.createElement("textarea");
        field.value = value;
        field.setAttribute("readonly", "");
        field.style.position = "fixed";
        field.style.opacity = "0";
        document.body.appendChild(field);
        field.select();
        const copied = document.execCommand("copy");
        field.remove();
        return copied;
    }
})();
