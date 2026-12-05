(() => {
    "use strict";

    const root = document.querySelector("[data-wheel-root]");
    if (!root) return;

    const disk = root.querySelector("[data-wheel-disk]");
    const spinButton = root.querySelector("[data-spin-button]");
    const turnCount = root.querySelector("[data-turn-count]");
    const message = root.querySelector("[data-spin-message]");
    const resultBackdrop = root.querySelector("[data-result-backdrop]");
    const resultTitle = root.querySelector("[data-result-title]");
    const resultDescription = root.querySelector("[data-result-description]");
    const resultIcon = root.querySelector("[data-result-icon]");
    const voucherWrap = root.querySelector("[data-voucher-wrap]");
    const voucherCode = root.querySelector("[data-voucher-code]");
    const copyVoucher = root.querySelector("[data-copy-voucher]");
    const historyList = root.querySelector("[data-history-list]");
    const emptyHistory = root.querySelector("[data-history-empty]");
    const confettiCanvas = root.querySelector("[data-confetti]");
    const colors = ["#b51f2b", "#14734b", "#c89227", "#1a5b43", "#d84b4b", "#277a5b", "#aa7620", "#246c4e", "#d2383d"];
    let segments = readSegments();
    let rotation = 0;
    let requestId = createRequestId();
    let isSpinning = false;
    let confettiFrame = 0;

    function readSegments() {
        return Array.from(disk.querySelectorAll(".wheel-sector-label")).map((label, index) => {
            const icon = label.querySelector("i");
            const name = label.querySelector("small");
            return {
                id: label.dataset.segmentId || "",
                name: name ? name.textContent : "",
                icon: label.dataset.icon || (icon ? icon.className.replace("bi ", "") : "bi-gift"),
                imageUrl: label.dataset.imageUrl || "",
                weight: Number(label.dataset.weight) || 1,
                color: colors[index % colors.length]
            };
        });
    }

    function safeImageUrl(value) {
        if (!value) return "";
        try {
            const url = new URL(value, window.location.href);
            return url.origin === window.location.origin || url.protocol === "https:"
                ? url.href
                : "";
        } catch {
            return "";
        }
    }

    function createRequestId() {
        const bytes = new Uint8Array(16);
        window.crypto.getRandomValues(bytes);
        return Array.from(bytes, byte => byte.toString(16).padStart(2, "0")).join("");
    }

    function renderSegments(items) {
        if (!Array.isArray(items) || items.length === 0) return;
        const valid = items.filter(item => item && typeof item.id === "string" && Number(item.weight) > 0);
        if (valid.length === 0) return;
        const total = valid.reduce((sum, item) => sum + Number(item.weight), 0);
        let cursor = 0;
        const stops = [];
        disk.replaceChildren();
        valid.forEach((item, index) => {
            const weight = Number(item.weight);
            const end = cursor + weight * 360 / total;
            const color = colors[index % colors.length];
            stops.push(`${color} ${cursor}deg ${end}deg`);
            const label = document.createElement("span");
            label.className = "wheel-sector-label";
            label.dataset.segmentId = item.id;
            label.dataset.weight = String(weight);
            const midpoint = cursor + (end - cursor) / 2;
            label.style.setProperty("--mid-angle", `${midpoint}deg`);
            label.style.setProperty("--counter-angle", `${-midpoint}deg`);
            const icon = document.createElement("i");
            icon.className = `bi ${/^bi-[a-z0-9-]{2,40}$/.test(item.icon) ? item.icon : "bi-gift"}`;
            icon.setAttribute("aria-hidden", "true");
            const imageUrl = safeImageUrl(item.imageUrl);
            if (imageUrl) {
                const image = document.createElement("img");
                image.src = imageUrl;
                image.alt = "";
                image.onerror = () => image.remove();
                label.append(icon, image);
            } else {
                label.append(icon);
            }
            const name = document.createElement("small");
            name.textContent = item.name || "";
            label.append(name);
            disk.append(label);
            cursor = end;
        });
        const center = document.createElement("span");
        center.className = "wheel-center";
        const centerIcon = document.createElement("i");
        centerIcon.className = "bi bi-book-half";
        center.append(centerIcon);
        disk.append(center);
        disk.style.background = `conic-gradient(from -90deg, ${stops.join(", ")})`;
        segments = valid;
    }

    function setMessage(text, isError) {
        message.textContent = text || "";
        message.classList.toggle("is-error", Boolean(isError));
    }

    function openResult(data) {
        const won = data.code !== "no_prize";
        resultTitle.textContent = won ? (data.prizeName || "Chúc mừng bạn!") : "Hẹn bạn lần sau nhé!";
        resultDescription.textContent = data.prizeDescription || data.message || "";
        resultIcon.classList.toggle("is-no-prize", !won);
        voucherWrap.hidden = !data.voucherCode;
        voucherCode.textContent = data.voucherCode || "";
        resultBackdrop.hidden = false;
        document.body.classList.add("wheel-result-open");
        if (won) startConfetti();
    }

    function closeResult() {
        resultBackdrop.hidden = true;
        document.body.classList.remove("wheel-result-open");
        stopConfetti();
    }

    function addHistory(data) {
        if (!historyList) return;
        if (emptyHistory) emptyHistory.remove();
        const item = document.createElement("li");
        const copy = document.createElement("span");
        const prize = document.createElement("strong");
        const time = document.createElement("small");
        const status = document.createElement("b");
        prize.textContent = data.prizeName || "Chúc may mắn lần sau";
        time.textContent = new Intl.DateTimeFormat("vi-VN", {
            dateStyle: "short", timeStyle: "short", timeZone: "Asia/Ho_Chi_Minh"
        }).format(new Date());
        status.textContent = data.code === "no_prize" ? "Chúc may mắn lần sau" : data.voucherCode ? "Voucher đã cấp" : "Đang xử lý";
        copy.append(prize, time);
        item.append(copy, status);
        historyList.prepend(item);
    }

    function animateToPrize(data) {
        renderSegments(data.segments);
        const winnerIndex = segments.findIndex(segment => segment.id === data.prizeId);
        if (winnerIndex < 0) {
            openResult(data);
            return Promise.resolve();
        }
        const total = segments.reduce((sum, segment) => sum + segment.weight, 0);
        const before = segments.slice(0, winnerIndex).reduce((sum, segment) => sum + segment.weight, 0);
        const midpoint = (before + segments[winnerIndex].weight / 2) * 360 / total;
        const currentOrientation = ((rotation % 360) + 360) % 360;
        const delta = ((360 - midpoint - currentOrientation) % 360 + 360) % 360;
        rotation += 6 * 360 + delta;
        disk.style.transition = "transform 5.2s cubic-bezier(.12,.72,.12,1)";
        disk.style.transform = `rotate(${rotation}deg)`;
        return new Promise(resolve => {
            window.setTimeout(() => {
                disk.style.transition = "";
                resolve();
            }, 5350);
        });
    }

    async function spin() {
        if (isSpinning || !spinButton) return;
        isSpinning = true;
        spinButton.disabled = true;
        setMessage("Đang xác nhận lượt quay an toàn...", false);
        try {
            const tokenInput = root.querySelector('input[name="__RequestVerificationToken"]');
            const response = await fetch(root.dataset.spinUrl, {
                method: "POST",
                credentials: "same-origin",
                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": tokenInput ? tokenInput.value : ""
                },
                body: JSON.stringify({ requestId })
            });
            const data = await response.json();
            if (response.status === 401 && data.loginUrl) {
                window.location.assign(data.loginUrl);
                return;
            }
            if (!response.ok || !data.success) {
                setMessage(data.message || "Không thể quay lúc này. Vui lòng thử lại.", true);
                requestId = createRequestId();
                return;
            }

            requestId = createRequestId();
            turnCount.textContent = String(data.remainingTurns);
            if (data.remainingTurns <= 0) {
                spinButton.disabled = true;
            }
            await animateToPrize(data);
            setMessage(data.message || "Lượt quay đã hoàn tất.", false);
            addHistory(data);
            openResult(data);
        } catch {
            setMessage("Không thể kết nối để quay. Vui lòng thử lại.", true);
        } finally {
            isSpinning = false;
            if (spinButton && Number(turnCount.textContent) > 0) spinButton.disabled = false;
        }
    }

    function startConfetti() {
        const context = confettiCanvas.getContext("2d");
        if (!context) return;
        const width = confettiCanvas.width = window.innerWidth * window.devicePixelRatio;
        const height = confettiCanvas.height = window.innerHeight * window.devicePixelRatio;
        confettiCanvas.style.width = `${window.innerWidth}px`;
        confettiCanvas.style.height = `${window.innerHeight}px`;
        context.scale(window.devicePixelRatio, window.devicePixelRatio);
        const pieces = Array.from({ length: 95 }, (_, index) => ({
            x: (index * 97) % window.innerWidth,
            y: -((index * 53) % window.innerHeight),
            speed: 2 + index % 5,
            sway: (index % 7 - 3) * .5,
            size: 3 + index % 5,
            color: colors[index % colors.length],
            angle: index % 6
        }));
        const draw = () => {
            context.clearRect(0, 0, window.innerWidth, window.innerHeight);
            pieces.forEach(piece => {
                piece.y += piece.speed;
                piece.x += piece.sway;
                piece.angle += .05;
                context.save();
                context.translate(piece.x, piece.y);
                context.rotate(piece.angle);
                context.fillStyle = piece.color;
                context.fillRect(-piece.size / 2, -piece.size / 2, piece.size, piece.size * .65);
                context.restore();
            });
            confettiFrame = window.requestAnimationFrame(draw);
        };
        draw();
        window.setTimeout(stopConfetti, 4200);
    }

    function stopConfetti() {
        if (confettiFrame) window.cancelAnimationFrame(confettiFrame);
        confettiFrame = 0;
        const context = confettiCanvas.getContext("2d");
        if (context) context.clearRect(0, 0, window.innerWidth, window.innerHeight);
    }

    spinButton?.addEventListener("click", spin);
    root.querySelector("[data-result-close]")?.addEventListener("click", closeResult);
    resultBackdrop?.addEventListener("click", event => {
        if (event.target === resultBackdrop) closeResult();
    });
    document.addEventListener("keydown", event => {
        if (event.key === "Escape" && resultBackdrop && !resultBackdrop.hidden) closeResult();
    });
    copyVoucher?.addEventListener("click", async () => {
        try {
            await navigator.clipboard.writeText(voucherCode.textContent || "");
            copyVoucher.textContent = "Đã chép";
        } catch {
            copyVoucher.textContent = "Không thể chép";
        }
    });

    root.querySelectorAll(".wheel-avatar img").forEach(image => {
        image.addEventListener("error", () => {
            const fallback = document.createElement("i");
            fallback.className = "bi bi-person-fill";
            fallback.setAttribute("aria-hidden", "true");
            image.replaceWith(fallback);
        }, { once: true });
    });
})();
