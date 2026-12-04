(() => {
    const section = document.querySelector("[data-christmas-space]");
    if (!section) return;

    const track = section.querySelector("[data-christmas-track]");
    const products = [...section.querySelectorAll("[data-christmas-product]")];
    const noResults = section.querySelector("[data-christmas-no-results]");
    const status = section.querySelector("[data-christmas-filter-status]");

    const setFilter = categoryId => {
        let visibleCount = 0;
        for (const product of products) {
            const visible = !categoryId || product.dataset.categoryId === categoryId;
            product.hidden = !visible;
            if (visible) visibleCount++;
        }
        if (noResults) noResults.hidden = visibleCount > 0;
        if (status) {
            status.textContent = categoryId
                ? `Đang lọc ${visibleCount} sản phẩm theo danh mục đã chọn.`
                : "";
        }
        if (track) track.scrollTo({ left: 0, behavior: "smooth" });
    };

    section.querySelectorAll("[data-christmas-filter]").forEach(link => {
        link.addEventListener("click", () => {
            setFilter(link.dataset.christmasFilter || "");
            section.querySelectorAll("[data-christmas-filter]")
                .forEach(item => item.classList.toggle("selected",
                    item === link));
        });
    });

    section.querySelector("[data-christmas-previous]")
        ?.addEventListener("click", () => {
            track?.scrollBy({
                left: -Math.max(track.clientWidth * 0.75, 220),
                behavior: "smooth"
            });
        });
    section.querySelector("[data-christmas-next]")
        ?.addEventListener("click", () => {
            track?.scrollBy({
                left: Math.max(track.clientWidth * 0.75, 220),
                behavior: "smooth"
            });
        });
})();
