(() => {
    const form = document.getElementById("christmasForm");
    if (!form) return;

    const categoryList = document.getElementById("christmasCategories");
    const productList = document.getElementById("christmasSelectedProducts");
    const categoryTemplate = document.getElementById("christmasCategoryTemplate");
    const emptyProducts = document.getElementById("christmasProductsEmpty");
    const searchResults = document.getElementById("christmasBookSearchResults");
    const searchMessage = document.getElementById("christmasBookSearchMessage");
    const searchQuery = document.getElementById("christmasBookQuery");
    const searchCategory = document.getElementById("christmasBookCategory");
    const searchButton = document.getElementById("christmasBookSearchButton");
    const currency = new Intl.NumberFormat("vi-VN", {
        maximumFractionDigits: 2
    });

    const makeElement = (tagName, className, text) => {
        const element = document.createElement(tagName);
        if (className) element.className = className;
        if (text !== undefined) element.textContent = text;
        return element;
    };

    const selectedIds = () => new Set(
        [...productList.querySelectorAll("[data-selected-product]")]
            .map(item => item.dataset.selectedProduct)
    );

    const updateEmptyProducts = () => {
        if (emptyProducts) emptyProducts.hidden = selectedIds().size > 0;
    };

    const getCategories = () => [...categoryList.querySelectorAll("[data-christmas-category]")]
        .map(row => ({
            id: row.querySelector('input[name$=".Id"]')?.value || "",
            name: row.querySelector('input[name$=".Name"]')?.value.trim() || "",
            active: row.querySelector('input[name$=".IsActive"][type="checkbox"]')?.checked !== false
        }))
        .filter(category => category.id && category.name);

    const updateProductCategoryOptions = () => {
        const categories = getCategories();
        for (const select of productList.querySelectorAll("[data-product-category]")) {
            const selected = select.value;
            select.replaceChildren(new Option("Sản phẩm nổi bật chung", ""));
            for (const category of categories) {
                const option = new Option(
                    category.active ? category.name : `${category.name} (đang ẩn)`,
                    category.id
                );
                select.add(option);
            }
            select.value = categories.some(category => category.id === selected)
                ? selected
                : "";
        }
    };

    const reindexCategories = () => {
        const rows = [...categoryList.querySelectorAll("[data-christmas-category]")];
        rows.forEach((row, index) => {
            row.dataset.categoryId = row.querySelector('input[name$=".Id"]')?.value || "";
            for (const input of row.querySelectorAll("[name]")) {
                input.name = input.name.replace(/^Categories\[\d+\]/, `Categories[${index}]`);
            }
            for (const element of row.querySelectorAll("[id]")) {
                element.id = element.id.replace(
                    /christmas-category-(name|book|image|order)-\d+/,
                    `christmas-category-$1-${index}`
                );
            }
            for (const label of row.querySelectorAll("label[for]")) {
                label.htmlFor = label.htmlFor.replace(
                    /christmas-category-(name|book|image|order)-\d+/,
                    `christmas-category-$1-${index}`
                );
            }
        });
        categoryList.dataset.nextIndex = String(rows.length);
        updateProductCategoryOptions();
    };

    const reindexProducts = () => {
        const rows = [...productList.querySelectorAll("[data-selected-product]")];
        rows.forEach((row, index) => {
            for (const input of row.querySelectorAll("[name]")) {
                input.name = input.name.replace(/^Products\[\d+\]/, `Products[${index}]`);
            }
            for (const element of row.querySelectorAll("[id]")) {
                element.id = element.id.replace(/Products_\d+__/, `Products_${index}__`);
            }
        });
        productList.dataset.nextIndex = String(rows.length);
        updateEmptyProducts();
    };

    const appendField = (container, labelText, name, type, value, options = {}) => {
        const wrapper = makeElement("div", options.wrapperClass || "");
        const input = makeElement("input", "form-control");
        const id = `christmas-${name.replace(/[^a-zA-Z0-9]/g, "-")}`;
        const label = makeElement("label", "form-label", labelText);
        label.htmlFor = id;
        input.id = id;
        input.name = name;
        input.type = type;
        input.value = value ?? "";
        if (options.min !== undefined) input.min = options.min;
        if (options.step !== undefined) input.step = options.step;
        wrapper.append(label, input);
        container.append(wrapper);
        return input;
    };

    const addProduct = book => {
        if (!book.id || selectedIds().has(book.id)) return;

        const index = Number.parseInt(productList.dataset.nextIndex || "0", 10);
        const row = makeElement("article", "christmas-selected-product");
        row.dataset.selectedProduct = book.id;

        const info = makeElement("div", "christmas-selected-product-info");
        if (book.imageUrl) {
            const image = makeElement("img");
            image.src = book.imageUrl;
            image.alt = "";
            image.loading = "lazy";
            info.append(image);
        }
        const copy = makeElement("div");
        copy.append(
            makeElement("strong", "", book.title),
            makeElement("small", "", book.author || ""),
            makeElement(
                "small",
                "",
                `Giá: ${currency.format(Number(book.price))} đ · Tồn: ${book.stock}`
            )
        );
        info.append(copy);

        const fields = makeElement("div", "christmas-selected-product-fields");
        const idInput = makeElement("input");
        idInput.type = "hidden";
        idInput.name = `Products[${index}].BookId`;
        idInput.value = book.id;
        fields.append(idInput);

        const categoryWrapper = makeElement("div");
        const categoryLabel = makeElement("label", "form-label", "Danh mục");
        const categorySelect = makeElement("select", "form-select");
        categorySelect.name = `Products[${index}].ChristmasCategoryId`;
        categorySelect.dataset.productCategory = "";
        categoryWrapper.append(categoryLabel, categorySelect);
        fields.append(categoryWrapper);
        appendField(
            fields,
            "Thứ tự",
            `Products[${index}].SortOrder`,
            "number",
            index,
            { min: "0", step: "1" }
        );

        const featuredLabel = makeElement("label", "form-check christmas-featured-check");
        const featuredInput = makeElement("input", "form-check-input");
        featuredInput.type = "checkbox";
        featuredInput.name = `Products[${index}].IsFeatured`;
        featuredInput.value = "true";
        const featuredHidden = makeElement("input");
        featuredHidden.type = "hidden";
        featuredHidden.name = `Products[${index}].IsFeatured`;
        featuredHidden.value = "false";
        featuredLabel.append(featuredInput, featuredHidden);
        featuredLabel.append(makeElement("span", "form-check-label", "Nổi bật"));
        fields.append(featuredLabel);

        const remove = makeElement("button", "btn btn-sm btn-outline-danger", "Bỏ chọn");
        remove.type = "button";
        remove.dataset.removeProduct = "";
        fields.append(remove);
        row.append(info, fields);
        productList.append(row);
        reindexProducts();
        updateProductCategoryOptions();
    };

    const renderBook = book => {
        const row = makeElement("div", "christmas-book-result");
        if (book.imageUrl) {
            const image = makeElement("img");
            image.src = book.imageUrl;
            image.alt = "";
            image.loading = "lazy";
            row.append(image);
        }

        const copy = makeElement("div", "christmas-book-result-copy");
        copy.append(
            makeElement("strong", "", book.title),
            makeElement(
                "small",
                "",
                `${book.author || ""}${book.isbn ? ` · ISBN ${book.isbn}` : ""}`
            ),
            makeElement(
                "small",
                "",
                `${book.categoryName || "Chưa phân loại"} · ${currency.format(Number(book.price))} đ · Tồn ${book.stock}`
            )
        );
        const addButton = makeElement("button", "btn btn-sm btn-outline-danger", "Chọn");
        addButton.type = "button";
        addButton.disabled = selectedIds().has(book.id);
        addButton.addEventListener("click", () => {
            addProduct(book);
            addButton.disabled = true;
        });
        row.append(copy, addButton);
        return row;
    };

    const searchBooks = async () => {
        searchResults.replaceChildren();
        searchMessage.textContent = "Đang tìm sách...";
        searchButton.disabled = true;
        try {
            const query = new URLSearchParams({
                query: searchQuery.value.trim(),
                categoryId: searchCategory.value
            });
            const response = await fetch(`${form.dataset.searchUrl}?${query}`, {
                headers: { Accept: "application/json" }
            });
            if (!response.ok) throw new Error("Không thể tải danh sách sách.");

            const books = await response.json();
            if (books.length === 0) {
                searchMessage.textContent = "Không tìm thấy sách phù hợp còn kinh doanh.";
                return;
            }

            searchMessage.textContent = `Tìm thấy ${books.length} sách phù hợp.`;
            for (const book of books) {
                searchResults.append(renderBook(book));
            }
        } catch (error) {
            searchMessage.textContent = error instanceof Error
                ? error.message
                : "Đã xảy ra lỗi khi tìm sách.";
        } finally {
            searchButton.disabled = false;
        }
    };

    document.getElementById("addChristmasCategory")
        ?.addEventListener("click", () => {
            const index = Number.parseInt(categoryList.dataset.nextIndex || "0", 10);
            const id = crypto.randomUUID().replace(/-/g, "");
            const html = categoryTemplate.innerHTML
                .replaceAll("__INDEX__", String(index))
                .replaceAll("__ID__", id);
            categoryList.insertAdjacentHTML("beforeend", html);
            reindexCategories();
        });

    searchButton.addEventListener("click", searchBooks);
    searchQuery.addEventListener("keydown", event => {
        if (event.key === "Enter") {
            event.preventDefault();
            searchBooks();
        }
    });

    categoryList.addEventListener("click", event => {
        if (!event.target.closest("[data-remove-category]")) return;
        event.target.closest("[data-christmas-category]")?.remove();
        reindexCategories();
    });

    categoryList.addEventListener("input", event => {
        if (event.target.matches('input[name$=".Name"], input[name$=".IsActive"]'))
            updateProductCategoryOptions();
    });

    categoryList.addEventListener("change", event => {
        if (!event.target.matches("[data-category-image-input]")) return;
        const preview = event.target.closest("[data-christmas-category]")
            ?.querySelector("[data-category-preview]");
        if (!preview) return;
        preview.replaceChildren();
        const file = event.target.files?.[0];
        if (file) {
            const image = makeElement("img");
            image.src = URL.createObjectURL(file);
            image.alt = "Xem trước ảnh danh mục";
            preview.append(image);
        }
    });

    productList.addEventListener("click", event => {
        if (!event.target.closest("[data-remove-product]")) return;
        event.target.closest("[data-selected-product]")?.remove();
        reindexProducts();
    });

    document.querySelectorAll("[data-remove-image]").forEach(button => {
        button.addEventListener("click", () => {
            button.closest("[data-hero-image]")?.remove();
        });
    });

    document.querySelectorAll("[data-image-preview-input]").forEach(input => {
        input.addEventListener("change", () => {
            const preview = document.getElementById(input.dataset.imagePreviewInput);
            if (!preview) return;
            const file = input.files?.[0];
            if (!file) return;
            preview.replaceChildren();
            const image = makeElement("img");
            image.src = URL.createObjectURL(file);
            image.alt = "Xem trước ảnh đã chọn";
            preview.append(image);
        });
    });

    const heroInput = document.getElementById("heroBannerFiles");
    heroInput?.addEventListener("change", () => {
        const previewList = document.getElementById("heroBannerPreviews");
        for (const file of heroInput.files || []) {
            const preview = makeElement("div", "christmas-image-preview");
            const image = makeElement("img");
            image.src = URL.createObjectURL(file);
            image.alt = `Xem trước ${file.name}`;
            preview.append(image);
            previewList.append(preview);
        }
    });

    form.addEventListener("submit", () => {
        reindexCategories();
        reindexProducts();
    });

    reindexCategories();
    updateEmptyProducts();
})();
