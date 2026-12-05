(() => {
    const renumberBenefits = (list) => {
        const tierIndex = list.dataset.tierIndex;
        list.querySelectorAll(".membership-benefit-row").forEach((row, index) => {
            row.querySelectorAll("input").forEach((input) => {
                const match = input.name.match(/\.Benefits\[\d+\]\.(.+)$/);
                if (match)
                    input.name = `Tiers[${tierIndex}].Benefits[${index}].${match[1]}`;
            });
        });
    };

    document.querySelectorAll("[data-benefit-list]").forEach((list) => {
        const tierCard = list.closest(".card");
        const addButton = tierCard.querySelector("[data-add-benefit]");

        list.addEventListener("click", (event) => {
            const button = event.target.closest("[data-remove-benefit]");
            if (!button)
                return;

            button.closest(".membership-benefit-row").remove();
            renumberBenefits(list);
        });

        addButton.addEventListener("click", () => {
            const tierIndex = list.dataset.tierIndex;
            const benefitIndex = list.querySelectorAll(".membership-benefit-row").length;
            const row = document.createElement("div");
            row.className = "row g-2 align-items-center mb-3 membership-benefit-row";

            const nameColumn = document.createElement("div");
            nameColumn.className = "col-lg-3";
            const name = document.createElement("input");
            name.className = "form-control";
            name.name = `Tiers[${tierIndex}].Benefits[${benefitIndex}].Name`;
            name.placeholder = "Tên quyền lợi";
            name.maxLength = 80;
            nameColumn.append(name);

            const descriptionColumn = document.createElement("div");
            descriptionColumn.className = "col-lg-7";
            const description = document.createElement("input");
            description.className = "form-control";
            description.name = `Tiers[${tierIndex}].Benefits[${benefitIndex}].Description`;
            description.placeholder = "Mô tả quyền lợi";
            description.maxLength = 300;
            descriptionColumn.append(description);

            const enabledColumn = document.createElement("div");
            enabledColumn.className = "col-lg-2";
            const switchWrapper = document.createElement("div");
            switchWrapper.className = "form-check form-switch";
            const enabled = document.createElement("input");
            enabled.type = "checkbox";
            enabled.className = "form-check-input";
            enabled.name = `Tiers[${tierIndex}].Benefits[${benefitIndex}].Enabled`;
            enabled.value = "true";
            enabled.checked = true;
            enabled.id = `tier-${tierIndex}-benefit-${benefitIndex}-enabled`;
            const enabledFallback = document.createElement("input");
            enabledFallback.type = "hidden";
            enabledFallback.name = enabled.name;
            enabledFallback.value = "false";
            const enabledLabel = document.createElement("label");
            enabledLabel.className = "form-check-label";
            enabledLabel.htmlFor = enabled.id;
            enabledLabel.textContent = "Hiển thị";
            switchWrapper.append(enabled, enabledFallback, enabledLabel);
            enabledColumn.append(switchWrapper);

            const actions = document.createElement("div");
            actions.className = "col-lg-12 text-end";
            const remove = document.createElement("button");
            remove.type = "button";
            remove.className = "btn btn-sm btn-outline-secondary";
            remove.dataset.removeBenefit = "";
            remove.textContent = "Xóa quyền lợi";
            actions.append(remove);

            row.append(nameColumn, descriptionColumn, enabledColumn, actions);
            list.append(row);
            name.focus();
        });
    });
})();
