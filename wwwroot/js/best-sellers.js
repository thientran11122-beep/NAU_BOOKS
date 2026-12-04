(() => {
    const root = document.querySelector("[data-best-sellers]");
    if (!root) return;

    const detail = root.querySelector("[data-best-seller-detail]");
    if (!detail) return;

    const detailImage = detail.querySelector("[data-detail-image]");
    const imagePlaceholder = detail.querySelector("[data-detail-image-placeholder]");
    const publisherRow = detail.querySelector("[data-detail-publisher-row]");
    const originalPrice = detail.querySelector("[data-detail-original-price]");
    const discount = detail.querySelector("[data-detail-discount]");
    const ratingScore = detail.querySelector("[data-detail-rating]");
    const ratingStars = detail.querySelector("[data-detail-stars]");
    const reviewCount = detail.querySelector("[data-detail-review-count]");
    const cartBookId = detail.querySelector("[data-cart-book-id]");
    const cartButton = detail.querySelector("[data-cart-button]");
    const detailsLink = detail.querySelector("[data-details-link]");
    const options = Array.from(root.querySelectorAll("[data-best-seller-option]"));

    const setText = (selector, value) => {
        const element = detail.querySelector(selector);
        if (element) element.textContent = value || "";
    };

    options.forEach((option) => {
        option.addEventListener("click", () => {
            options.forEach((item) => {
                const isSelected = item === option;
                item.classList.toggle("active", isSelected);
                item.setAttribute("aria-pressed", String(isSelected));
            });

            const data = option.dataset;
            const hasImage = Boolean(data.imageUrl);
            if (detailImage) {
                detailImage.hidden = !hasImage;
                detailImage.alt = data.title || "";
                if (hasImage && detailImage.src !== new URL(data.imageUrl, location.href).href) {
                    detailImage.src = data.imageUrl;
                }
            }
            if (imagePlaceholder) imagePlaceholder.hidden = hasImage;

            setText("[data-detail-title]", data.title);
            setText("[data-detail-author]", data.author);
            setText("[data-detail-publisher]", data.publisher);
            setText("[data-detail-rank]", data.rankLabel);
            setText("[data-detail-price]", data.priceText);
            setText("[data-detail-review-count]", data.reviewCountText);
            setText("[data-detail-sold]", data.soldText);
            setText(
                "[data-detail-description]",
                data.description || option.dataset.emptyDescription
            );

            if (publisherRow) {
                publisherRow.hidden = !data.publisher;
            }
            if (originalPrice) {
                originalPrice.textContent = data.originalPriceText || "";
                originalPrice.hidden = data.hasDiscount !== "true";
            }
            if (discount) {
                discount.textContent = data.discountText || "";
                discount.hidden = data.hasDiscount !== "true";
            }

            const numericRating = Number(data.rating);
            const count = Number(data.reviewCount);
            if (ratingScore) {
                ratingScore.textContent = count > 0
                    ? `${data.ratingText}/5`
                    : "—";
            }
            if (ratingStars) {
                const filledStars = count > 0
                    ? Math.max(0, Math.min(5, Math.round(numericRating)))
                    : 0;
                ratingStars.textContent =
                    "★".repeat(filledStars) + "☆".repeat(5 - filledStars);
            }

            if (cartBookId) cartBookId.value = data.bookId || "";
            if (cartButton) cartButton.disabled = Number(data.stock) <= 0;
            if (detailsLink) detailsLink.href = data.detailsUrl || "#";
        });
    });
})();
