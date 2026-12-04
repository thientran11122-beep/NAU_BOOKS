(() => {
    const form = document.getElementById("flashSaleForm");
    if (!form) return;

    const searchUrl = form.dataset.searchUrl;
    const results = document.getElementById("bookSearchResults");
    const message = document.getElementById("bookSearchMessage");
    const selectedBooks = document.getElementById("selectedBooks");
    const emptyState = document.getElementById("emptySelectedBooks");
    const searchInput = document.getElementById("bookSearchQuery");
    const categoryInput = document.getElementById("bookSearchCategory");
    const searchButton = document.getElementById("searchBooksButton");

    const makeElement = (tagName, className, text) => {
        const element = document.createElement(tagName);
        if (className) element.className = className;
        if (text !== undefined) element.textContent = text;
        return element;
    };

    const selectedIds = () => new Set(
        [...selectedBooks.querySelectorAll("[data-selected-book]")]
            .map(element => element.dataset.selectedBook)
    );

    const updateEmptyState = () => {
        if (emptyState) {
            emptyState.hidden = selectedIds().size > 0;
        }
    };

    const reindexSelectedBooks = () => {
        const cards = [...selectedBooks.querySelectorAll("[data-selected-book]")];
        cards.forEach((card, index) => {
            for (const input of card.querySelectorAll("[name]")) {
                input.name = input.name.replace(
                    /^Items\[\d+\]/,
                    `Items[${index}]`
                );
            }
        });
        selectedBooks.dataset.nextIndex = String(cards.length);
    };

    const addField = (container, labelText, name, type, value, options = {}) => {
        const wrapper = makeElement("div");
        const label = makeElement("label", "form-label", labelText);
        label.htmlFor = `flash-sale-${name.replace(/[^a-zA-Z0-9]/g, "-")}`;
        const input = makeElement("input", "form-control");
        input.id = label.htmlFor;
        input.name = name;
        input.type = type;
        input.value = value ?? "";
        input.min = options.min ?? "";
        input.step = options.step ?? "1";
        if (options.placeholder) input.placeholder = options.placeholder;
        wrapper.append(label, input);
        container.append(wrapper);
    };

    const addBook = book => {
        if (!book.id || selectedIds().has(book.id)) return;

        const index = Number.parseInt(selectedBooks.dataset.nextIndex || "0", 10);
        selectedBooks.dataset.nextIndex = String(index + 1);
        const card = makeElement("article", "flash-selected-book");
        card.dataset.selectedBook = book.id;

        const info = makeElement("div", "flash-selected-book-info");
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
            makeElement("span", "", book.author || ""),
            makeElement("small", "", `Giá hiện tại: ${Number(book.price).toLocaleString("vi-VN")} đ · Tồn: ${book.stock}`)
        );
        info.append(copy);

        const fields = makeElement("div", "flash-selected-book-fields");
        const bookId = makeElement("input");
        bookId.type = "hidden";
        bookId.name = `Items[${index}].BookId`;
        bookId.value = book.id;
        fields.append(bookId);
        addField(fields, "Giá Flash Sale", `Items[${index}].FlashPrice`, "number", "", {
            min: "0.01",
            step: "0.01"
        });
        addField(fields, "Giới hạn sản phẩm", `Items[${index}].MaximumQuantity`, "number", "", {
            min: "1",
            placeholder: "Không giới hạn"
        });
        addField(fields, "Thứ tự", `Items[${index}].SortOrder`, "number", index, {
            min: "0"
        });

        const remove = makeElement("button", "btn btn-sm btn-outline-danger remove-selected-book", "Bỏ chọn");
        remove.type = "button";
        fields.append(remove);
        card.append(info, fields);
        selectedBooks.append(card);
        updateEmptyState();
    };

    const renderBook = book => {
        const row = makeElement("div", "flash-book-search-result");
        if (book.imageUrl) {
            const image = makeElement("img");
            image.src = book.imageUrl;
            image.alt = "";
            image.loading = "lazy";
            row.append(image);
        }

        const copy = makeElement("div", "flash-book-search-result-copy");
        copy.append(
            makeElement("strong", "", book.title),
            makeElement("small", "", `${book.author || ""}${book.isbn ? ` · ISBN ${book.isbn}` : ""}`),
            makeElement("small", "", `${book.categoryName || "Chưa phân loại"} · ${Number(book.price).toLocaleString("vi-VN")} đ · Tồn ${book.stock}`)
        );

        const addButton = makeElement("button", "btn btn-sm btn-outline-danger", "Chọn");
        addButton.type = "button";
        addButton.disabled = selectedIds().has(book.id);
        addButton.addEventListener("click", () => {
            addBook(book);
            addButton.disabled = true;
        });
        row.append(copy, addButton);
        return row;
    };

    const searchBooks = async () => {
        results.replaceChildren();
        message.textContent = "Đang tìm sách...";
        searchButton.disabled = true;

        try {
            const query = new URLSearchParams({
                query: searchInput.value.trim(),
                categoryId: categoryInput.value
            });
            const response = await fetch(`${searchUrl}?${query}`, {
                headers: { "Accept": "application/json" }
            });
            if (!response.ok) {
                throw new Error("Không thể tải danh sách sách.");
            }

            const books = await response.json();
            if (books.length === 0) {
                message.textContent = "Không tìm thấy sách phù hợp còn kinh doanh.";
                return;
            }

            message.textContent = `Tìm thấy ${books.length} sách phù hợp.`;
            for (const book of books) {
                results.append(renderBook(book));
            }
        } catch (error) {
            message.textContent = error instanceof Error
                ? error.message
                : "Đã xảy ra lỗi khi tìm sách.";
        } finally {
            searchButton.disabled = false;
        }
    };

    searchButton.addEventListener("click", searchBooks);
    searchInput.addEventListener("keydown", event => {
        if (event.key === "Enter") {
            event.preventDefault();
            searchBooks();
        }
    });
    selectedBooks.addEventListener("click", event => {
        const removeButton = event.target.closest(".remove-selected-book");
        if (!removeButton) return;
        removeButton.closest("[data-selected-book]")?.remove();
        reindexSelectedBooks();
        updateEmptyState();
    });

    form.addEventListener("submit", reindexSelectedBooks);
    updateEmptyState();
    searchBooks();
})();
