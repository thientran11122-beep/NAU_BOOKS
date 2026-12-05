(() => {
    const feedback = document.querySelector(".voucher-copy-feedback");
    let feedbackTimeout;

    const showFeedback = (message) => {
        if (!feedback) return;
        feedback.textContent = message;
        feedback.classList.add("is-visible");
        window.clearTimeout(feedbackTimeout);
        feedbackTimeout = window.setTimeout(
            () => feedback.classList.remove("is-visible"),
            2200);
    };

    document.addEventListener("click", async (event) => {
        const button = event.target.closest("[data-copy-code]");
        if (!button) return;

        const code = button.dataset.copyCode;
        if (!code) return;

        try {
            await navigator.clipboard.writeText(code);
            showFeedback("Đã sao chép mã " + code);
        } catch {
            const input = document.createElement("textarea");
            input.value = code;
            input.setAttribute("readonly", "");
            input.style.position = "fixed";
            input.style.opacity = "0";
            document.body.appendChild(input);
            input.select();
            const copied = document.execCommand("copy");
            input.remove();
            showFeedback(copied ? "Đã sao chép mã " + code : "Không thể sao chép mã.");
        }
    });

    const countdowns = Array.from(document.querySelectorAll("[data-countdown]"));
    if (countdowns.length) {
        const updateCountdowns = () => {
            const now = Date.now();
            for (const element of countdowns) {
                const endsAt = Number(element.dataset.endsAt);
                const remaining = endsAt - now;
                if (!Number.isFinite(endsAt) || remaining <= 0) {
                    element.textContent = "đã hết hạn";
                    continue;
                }

                const hours = Math.floor(remaining / 3600000);
                const minutes = Math.floor((remaining % 3600000) / 60000);
                const seconds = Math.floor((remaining % 60000) / 1000);
                element.textContent = hours > 24
                    ? `${Math.floor(hours / 24)} ngày ${hours % 24} giờ`
                    : `${hours} giờ ${minutes} phút ${seconds} giây`;
            }
        };

        updateCountdowns();
        window.setInterval(updateCountdowns, 1000);
    }
})();
