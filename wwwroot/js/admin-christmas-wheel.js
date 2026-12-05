(() => {
    "use strict";

    const form = document.querySelector("#wheel-admin-form");
    const rows = form?.querySelector("[data-prizes]");
    const template = form?.querySelector("#wheel-prize-template");
    if (!form || !rows || !template) return;
    const feedback = form.querySelector("[data-prize-feedback]");
    const prizeCount = form.querySelector("[data-prize-count]");
    const prizeTotal = form.querySelector("[data-prize-total]");
    const emptyMessage = rows.querySelector("[data-no-prizes]");

    function getPrizeRows() {
        return Array.from(rows.children)
            .filter(element => element.classList.contains("wheel-admin-prize"));
    }

    function updateRow(row) {
        const type = row.querySelector("[data-reward-type]")?.value;
        const showVoucher = type === "VoucherPercentage" || type === "VoucherAmount";
        row.querySelectorAll("[data-voucher-field]").forEach(field => {
            field.hidden = !showVoucher;
        });
        const voucherSelect = row.querySelector("[data-voucher-template]");
        if (voucherSelect) {
            voucherSelect.disabled = !showVoucher;
            voucherSelect.required = showVoucher;
            const expectedType = type === "VoucherPercentage"
                ? ["Percentage", "Percent"]
                : ["FixedAmount", "Amount"];
            Array.from(voucherSelect.options).forEach(option => {
                if (!option.value) return;
                const matches = expectedType.includes(option.dataset.discountType);
                option.hidden = !matches;
                option.disabled = !matches;
                if (!matches && option.selected) voucherSelect.value = "";
            });
        }
        const quantity = row.querySelector('input[name$=".InitialQuantity"]');
        if (quantity) {
            quantity.disabled = type === "NoPrize";
            if (type === "NoPrize") quantity.value = "";
        }

        const remaining = row.querySelector("[data-remaining-display]");
        if (remaining) {
            if (type === "NoPrize") {
                remaining.textContent = "Không áp dụng";
            } else {
                const id = row.querySelector('input[name$=".Id"]')?.value;
                const initial = Number(quantity?.value);
                if (!id && Number.isFinite(initial) && initial >= 0) {
                    remaining.textContent = String(initial);
                } else if (id) {
                    const oldInitial = Number(remaining.dataset.currentInitial);
                    const oldRemaining = Number(remaining.dataset.currentRemaining);
                    const awarded = oldInitial - oldRemaining;
                    if (Number.isFinite(initial) && Number.isFinite(awarded)) {
                        remaining.textContent = String(Math.max(0, initial - awarded));
                    }
                } else {
                    remaining.textContent = "—";
                }
            }
        }
    }

    function renumberRows() {
        const prizeRows = getPrizeRows();
        prizeRows.forEach((row, index) => {
            row.querySelectorAll("[name]").forEach(input => {
                input.name = input.name.replace(/Prizes\[\d+\]/g, `Prizes[${index}]`);
            });
            row.querySelectorAll("[id]").forEach(input => {
                input.id = input.id.replace(/Prizes_\d+__/g, `Prizes_${index}__`);
            });
            row.querySelectorAll("[for]").forEach(label => {
                label.htmlFor = label.htmlFor.replace(/Prizes_\d+__/g, `Prizes_${index}__`);
            });
            row.querySelectorAll("[data-valmsg-for]").forEach(message => {
                message.dataset.valmsgFor = message.dataset.valmsgFor
                    .replace(/Prizes\[\d+\]/g, `Prizes[${index}]`);
            });
            const heading = row.querySelector(".wheel-admin-prize-heading strong");
            if (heading) heading.textContent = `Phần thưởng ${index + 1}`;
            updateRow(row);
        });
        rows.dataset.nextIndex = String(prizeRows.length);
        if (emptyMessage) emptyMessage.hidden = prizeRows.length > 0;
        if (prizeCount) prizeCount.textContent = `${prizeRows.length} giải`;
        updateSummary();
    }

    function updateSummary() {
        const prizeRows = getPrizeRows();
        const enabledRows = prizeRows.filter(row =>
            row.querySelector('input[type="checkbox"][name$=".IsActive"]')?.checked);
        const values = enabledRows.map(row => {
            const input = row.querySelector('input[name$=".ProbabilityPercent"]');
            return input?.value.trim() ? Number(input.value) : Number.NaN;
        });
        const validValues = values.filter(value => Number.isFinite(value));
        const total = validValues.reduce((sum, value) => sum + value, 0);
        if (prizeTotal) {
            prizeTotal.textContent = `${total.toLocaleString("vi-VN", {
                maximumFractionDigits: 2
            })}%`;
        }
        return {
            count: prizeRows.length,
            enabledCount: enabledRows.length,
            total,
            probabilitiesValid: values.length === enabledRows.length &&
                values.every(value => Number.isFinite(value) &&
                value >= 0 && value <= 100 &&
                    Math.abs(value * 100 - Math.round(value * 100)) < 0.000001)
        };
    }

    function addRow(preset) {
        const index = Number(rows.dataset.nextIndex) || 0;
        const fragment = template.content.cloneNode(true);
        fragment.querySelectorAll("[name]").forEach(input => {
            input.name = input.name.replaceAll("__index__", String(index));
        });
        fragment.querySelectorAll("[id]").forEach(input => {
            input.id = input.id.replaceAll("__index__", String(index));
        });
        const row = fragment.querySelector(".wheel-admin-prize");
        rows.append(fragment);
        if (emptyMessage) emptyMessage.hidden = true;
        if (feedback) feedback.textContent = "";
        if (preset) {
            row.querySelector('input[name$=".Name"]').value = preset.name;
            row.querySelector("[data-reward-type]").value = preset.type;
            row.querySelector('input[name$=".Description"]').value = preset.description || "";
        }
        const heading = row.querySelector(".wheel-admin-prize-heading strong");
        if (heading) heading.textContent = `Phần thưởng ${index + 1}`;
        updateRow(row);
        renumberRows();
    }

    rows.addEventListener("click", event => {
        const button = event.target.closest("[data-remove-prize]");
        if (!button) return;
        button.closest(".wheel-admin-prize")?.remove();
        if (feedback) feedback.textContent = "";
        renumberRows();
    });
    rows.addEventListener("input", () => {
        feedback && (feedback.textContent = "");
        getPrizeRows().forEach(updateRow);
        updateSummary();
    });
    rows.addEventListener("change", event => {
        if (event.target.matches("[data-reward-type]")) {
            updateRow(event.target.closest(".wheel-admin-prize"));
        }
        updateSummary();
    });
    form.querySelector("[data-add-prize]")?.addEventListener("click", () => addRow());
    form.querySelector("[data-add-sample]")?.addEventListener("click", () => {
        const select = form.querySelector("[data-prize-sample]");
        const option = select?.selectedOptions[0];
        if (!option?.dataset.name || !option.dataset.type) return;
        const normalizedName = option.dataset.name.trim().toLocaleLowerCase("vi-VN");
        const duplicate = getPrizeRows().find(row =>
            row.querySelector('input[name$=".Name"]')?.value.trim()
                .toLocaleLowerCase("vi-VN") === normalizedName);
        if (duplicate) {
            feedback.textContent = "Mẫu này đã có trong danh sách.";
            duplicate.scrollIntoView({ behavior: "smooth", block: "center" });
            select.value = "";
            return;
        }
        addRow({
            name: option.dataset.name,
            type: option.dataset.type,
            description: option.dataset.description
        });
        select.value = "";
    });

    rows.addEventListener("input", event => {
        if (event.target.matches('input[name$=".InitialQuantity"]')) {
            updateRow(event.target.closest(".wheel-admin-prize"));
        }
    });
    form.addEventListener("submit", event => {
        const summary = updateSummary();
        if (summary.count === 0) {
            event.preventDefault();
            feedback.textContent = "Hãy thêm ít nhất một phần thưởng.";
        } else if (summary.enabledCount === 0) {
            event.preventDefault();
            feedback.textContent = "Hãy bật ít nhất một phần thưởng.";
        } else if (!summary.probabilitiesValid) {
            event.preventDefault();
            feedback.textContent = "Xác suất của các giải đang bật phải lớn hơn 0, tối đa 2 chữ số thập phân.";
        } else if (Math.abs(summary.total - 100) > 0.000001) {
            event.preventDefault();
            feedback.textContent = "Tổng xác suất của các giải đang bật phải bằng 100%.";
        }
        if (event.defaultPrevented) {
            feedback.scrollIntoView({ behavior: "smooth", block: "center" });
        }
    });

    renumberRows();
})();
