(() => {
    const formatMoney = (value) =>
        new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 0 })
            .format(Math.max(0, Number(value) || 0)) + " đ";

    const updateSummary = (panel, data) => {
        const subtotal = panel.closest("section.container")?.querySelector("[data-voucher-subtotal]") ||
            document.querySelector("[data-voucher-subtotal]");
        const shipping = panel.closest("section.container")?.querySelector("[data-voucher-shipping]") ||
            document.querySelector("[data-voucher-shipping]");
        const discount = panel.closest("section.container")?.querySelector("[data-voucher-discount]") ||
            document.querySelector("[data-voucher-discount]");
        const discountRow = panel.closest("section.container")?.querySelector("[data-voucher-discount-row]") ||
            document.querySelector("[data-voucher-discount-row]");
        const total = panel.closest("section.container")?.querySelector("[data-voucher-total]") ||
            document.querySelector("[data-voucher-total]");
        const current = panel.querySelector("[data-voucher-current]");
        const removeButton = panel.querySelector("[data-voucher-remove]");
        const codeInput = panel.querySelector('input[name="code"]');

        if (subtotal) subtotal.textContent = formatMoney(data.subtotal);
        if (shipping) shipping.textContent = formatMoney(data.shippingFee);
        if (discount) discount.textContent = "−" + formatMoney(data.discount);
        if (discountRow) discountRow.classList.toggle("d-none", !(Number(data.discount) > 0));
        if (total) total.textContent = formatMoney(data.total);
        if (current) current.textContent = data.voucherCode
            ? "Đang áp dụng: " + data.voucherCode
            : "Chưa áp dụng mã";
        if (removeButton) removeButton.disabled = !data.voucherCode;
        if (codeInput && data.success && data.voucherCode)
            codeInput.value = data.voucherCode;

        const message = panel.querySelector("[data-voucher-message]");
        if (message) {
            message.textContent = data.message || "";
            message.classList.toggle("text-success", !!data.success);
            message.classList.toggle("text-danger", !data.success);
            message.classList.remove("text-muted");
        }
    };

    const send = async (panel, url, body) => {
        const token = panel.querySelector('input[name="__RequestVerificationToken"]')?.value ||
            document.querySelector('input[name="__RequestVerificationToken"]')?.value;
        const response = await fetch(url, {
            method: "POST",
            headers: {
                "Content-Type": "application/x-www-form-urlencoded;charset=UTF-8",
                "RequestVerificationToken": token || ""
            },
            body: new URLSearchParams(body)
        });

        if (!response.ok)
            throw new Error(response.status === 401
                ? "Vui lòng đăng nhập để sử dụng mã giảm giá."
                : "Không thể cập nhật mã giảm giá. Vui lòng tải lại trang.");
        return response.json();
    };

    const applyCode = async (form, button) => {
        const panel = form.closest("[data-voucher-panel]");
        const input = form.querySelector('input[name="code"]');
        if (!panel || !input || !button) return;

        button.disabled = true;
        try {
            const data = await send(panel, panel.dataset.applyUrl, { code: input.value });
            updateSummary(panel, data);
        } catch (error) {
            const message = panel.querySelector("[data-voucher-message]");
            if (message) {
                message.textContent = error.message;
                message.classList.add("text-danger");
                message.classList.remove("text-success", "text-muted");
            }
        } finally {
            button.disabled = false;
        }
    };

    document.addEventListener("submit", async (event) => {
        const form = event.target.closest("form[data-voucher-form]");
        if (!form) return;
        event.preventDefault();
        await applyCode(form, form.querySelector('button[type="submit"]'));
    });

    document.addEventListener("click", async (event) => {
        const button = event.target.closest("[data-voucher-apply]");
        if (!button) return;
        const form = button.closest("[data-voucher-form]");
        if (form) await applyCode(form, button);
    });

    document.addEventListener("click", async (event) => {
        const button = event.target.closest("[data-voucher-remove]");
        if (!button) return;

        const panel = button.closest("[data-voucher-panel]");
        if (!panel) return;
        button.disabled = true;
        try {
            const data = await send(panel, panel.dataset.removeUrl, {});
            updateSummary(panel, data);
            const input = panel.querySelector('input[name="code"]');
            if (input) input.value = "";
        } catch (error) {
            const message = panel.querySelector("[data-voucher-message]");
            if (message) {
                message.textContent = error.message;
                message.classList.add("text-danger");
                message.classList.remove("text-success", "text-muted");
            }
        } finally {
            button.disabled = false;
        }
    });
})();
