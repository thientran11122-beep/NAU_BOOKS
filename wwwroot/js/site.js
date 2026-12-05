document.addEventListener("DOMContentLoaded", function () {
    const categorySidebar = document.getElementById("categorySidebar");
    const categoryToggle = document.querySelector('[data-bs-target="#categorySidebar"]');
    if (categorySidebar) {
        categorySidebar.addEventListener("show.bs.offcanvas", function () {
            document.body.classList.add("category-sidebar-open");
            categoryToggle?.setAttribute("aria-expanded", "true");
        });
        categorySidebar.addEventListener("hidden.bs.offcanvas", function () {
            document.body.classList.remove("category-sidebar-open");
            categoryToggle?.setAttribute("aria-expanded", "false");
        });
    }

    const form = document.querySelector(".store-search[data-suggestions-url]");
    if (!form) return;

    const input = form.querySelector("#storeSearchInput");
    const panel = form.querySelector("#storeSearchSuggestions");
    const status = panel.querySelector(".store-search-status");
    const content = panel.querySelector(".store-search-content");
    const historyStorageKey = "nau-books.search-history";
    let history = readHistory();
    let debounceTimer;
    let activeRequest;
    let requestSequence = 0;
    let activeItemIndex = -1;
    let lastResponse = null;

    function readHistory() {
        try {
            const value = JSON.parse(window.localStorage.getItem(historyStorageKey) || "[]");
            return Array.isArray(value)
                ? value
                    .filter(item => typeof item === "string")
                    .map(item => item.trim().slice(0, 100))
                    .filter(Boolean)
                    .slice(0, 10)
                : [];
        } catch (error) {
            console.warn("Could not read local search history.", error);
            return [];
        }
    }

    function saveHistory() {
        try {
            window.localStorage.setItem(historyStorageKey, JSON.stringify(history));
        } catch (error) {
            console.warn("Could not save local search history.", error);
        }
    }

    function addToHistory(value) {
        const term = value.trim().replace(/\s+/g, " ").slice(0, 100);
        if (!term) return;

        history = [
            term,
            ...history.filter(item => item.toLocaleLowerCase() !== term.toLocaleLowerCase())
        ].slice(0, 10);
        saveHistory();
    }

    function createElement(tagName, className, text) {
        const element = document.createElement(tagName);
        if (className) element.className = className;
        if (text !== undefined) element.textContent = text;
        return element;
    }

    function createSection(title, clearButtonText) {
        const section = createElement("section", "store-search-section");
        const heading = createElement("div", "store-search-section-heading");
        heading.append(createElement("span", "", title));

        if (clearButtonText) {
            const clearButton = createElement("button", "store-search-clear", clearButtonText);
            clearButton.type = "button";
            clearButton.addEventListener("click", function () {
                history = [];
                saveHistory();
                if (lastResponse) renderSuggestions(lastResponse);
            });
            heading.append(clearButton);
        }

        section.append(heading);
        return section;
    }

    function createSearchButton(term, className) {
        const button = createElement("button", className, term);
        button.type = "button";
        button.setAttribute("data-suggestion-item", "");
        button.addEventListener("click", function () {
            input.value = term;
            form.requestSubmit();
        });
        return button;
    }

    function renderHistory(target) {
        if (history.length === 0) return;

        const section = createSection(
            form.dataset.historyText,
            form.dataset.clearHistoryText);
        const list = createElement("div", "store-search-chips");

        history.forEach(function (term) {
            const entry = createElement("div", "store-search-history-entry");
            entry.append(createSearchButton(term, "store-search-history-item"));

            const removeButton = createElement("button", "store-search-history-remove");
            removeButton.type = "button";
            removeButton.setAttribute("aria-label", form.dataset.removeHistoryText + ": " + term);
            const removeIcon = createElement("i", "bi bi-x");
            removeIcon.setAttribute("aria-hidden", "true");
            removeButton.append(removeIcon);
            removeButton.addEventListener("click", function () {
                history = history.filter(item => item !== term);
                saveHistory();
                if (lastResponse) renderSuggestions(lastResponse);
            });
            entry.append(removeButton);
            list.append(entry);
        });

        section.append(list);
        target.append(section);
    }

    function renderLinks(target, title, items, textProperty) {
        if (!Array.isArray(items) || items.length === 0) return;

        const section = createSection(title);
        const list = createElement("div", "store-search-chips");
        items.forEach(function (item) {
            const link = createElement("a", "store-search-chip");
            const icon = createElement(
                "i",
                textProperty === "name" ? "bi bi-bookmark" : "bi bi-search");
            icon.setAttribute("aria-hidden", "true");
            link.append(icon, createElement("span", "", item[textProperty]));
            link.href = item.url || "#";
            link.setAttribute("data-suggestion-item", "");
            if (textProperty === "text") {
                link.addEventListener("click", function () {
                    addToHistory(item[textProperty]);
                });
            }
            list.append(link);
        });
        section.append(list);
        target.append(section);
    }

    function formatPrice(value) {
        const amount = Number(value);
        if (!Number.isFinite(amount)) return "";

        return new Intl.NumberFormat(document.documentElement.lang || "vi-VN", {
            style: "currency",
            currency: "VND",
            maximumFractionDigits: 0
        }).format(amount);
    }

    function renderBooks(target, title, books) {
        if (!Array.isArray(books) || books.length === 0) return;

        const section = createSection(title);
        const list = createElement("div", "store-search-book-list");

        books.forEach(function (book) {
            const link = createElement("a", "store-search-book");
            link.href = book.url || "#";
            link.setAttribute("data-suggestion-item", "");
            link.addEventListener("click", function () {
                addToHistory(input.value);
            });

            const image = document.createElement("img");
            image.src = book.imageUrl || "/assets/naubooks-logo.png";
            image.alt = book.title || "";
            image.loading = "lazy";
            image.addEventListener("error", function () {
                image.src = "/assets/naubooks-logo.png";
            }, { once: true });

            const details = createElement("span", "store-search-book-info");
            details.append(createElement("span", "store-search-book-title", book.title || ""));
            if (book.author) {
                details.append(createElement("span", "store-search-book-author", book.author));
            }

            const price = createElement("span", "store-search-book-price");
            price.append(createElement("span", "", formatPrice(book.price)));
            if (Number(book.originalPrice) > Number(book.price)) {
                price.append(createElement("del", "", formatPrice(book.originalPrice)));
            }
            details.append(price);
            link.append(image, details);
            list.append(link);
        });

        section.append(list);
        target.append(section);
    }

    function renderSuggestions(data) {
        lastResponse = data;
        status.textContent = "";
        content.replaceChildren();
        activeItemIndex = -1;

        const isEmptyQuery = input.value.trim().length === 0;
        if (isEmptyQuery) renderHistory(content);

        renderLinks(
            content,
            form.dataset.categoriesText,
            data.categories,
            "name");

        if (isEmptyQuery) {
            renderLinks(
                content,
                form.dataset.hotKeywordsText,
                data.hotKeywords,
                "text");
            renderBooks(content, form.dataset.popularBooksText, data.popularBooks);
            renderBooks(content, form.dataset.newBooksText, data.newBooks);
        } else {
            renderBooks(content, form.dataset.searchResultsText, data.books);
            if (!data.books || data.books.length === 0) {
                content.append(createElement(
                    "div",
                    "store-search-empty",
                    form.dataset.noResultsText));
            }
        }

        panel.hidden = false;
        form.classList.add("is-open");
        input.setAttribute("aria-expanded", "true");
    }

    function closePanel() {
        window.clearTimeout(debounceTimer);
        if (activeRequest) activeRequest.abort();
        requestSequence++;
        panel.hidden = true;
        form.classList.remove("is-open");
        input.setAttribute("aria-expanded", "false");
        activeItemIndex = -1;
    }

    async function loadSuggestions(query) {
        if (activeRequest) activeRequest.abort();

        const sequence = ++requestSequence;
        activeRequest = new AbortController();
        status.textContent = form.dataset.searchingText;
        content.replaceChildren();
        panel.hidden = false;
        form.classList.add("is-open");
        input.setAttribute("aria-expanded", "true");

        const url = new URL(form.dataset.suggestionsUrl, window.location.origin);
        if (query) url.searchParams.set("q", query);

        try {
            const response = await fetch(url, {
                headers: { "Accept": "application/json" },
                signal: activeRequest.signal
            });
            if (!response.ok) throw new Error("Search suggestions request failed.");

            const data = await response.json();
            if (sequence !== requestSequence || query !== input.value.trim()) return;
            renderSuggestions(data);
        } catch (error) {
            if (error.name === "AbortError") return;
            if (sequence !== requestSequence) return;

            console.error("Could not load book search suggestions.", error);
            content.replaceChildren();
            status.textContent = form.dataset.requestErrorText;
        }
    }

    function scheduleSuggestions(query) {
        window.clearTimeout(debounceTimer);
        if (activeRequest) activeRequest.abort();

        debounceTimer = window.setTimeout(function () {
            loadSuggestions(query);
        }, 300);
    }

    function setActiveItem(direction) {
        const items = Array.from(panel.querySelectorAll("[data-suggestion-item]"));
        if (items.length === 0) return;

        activeItemIndex = activeItemIndex < 0
            ? (direction > 0 ? 0 : items.length - 1)
            : (activeItemIndex + direction + items.length) % items.length;

        items.forEach(function (item, index) {
            const isActive = index === activeItemIndex;
            item.classList.toggle("is-active", isActive);
            if (isActive) item.setAttribute("aria-current", "true");
            else item.removeAttribute("aria-current");
        });
        items[activeItemIndex].scrollIntoView({ block: "nearest" });
    }

    input.addEventListener("focus", function () {
        if (panel.hidden) scheduleSuggestions(input.value.trim());
    });

    input.addEventListener("input", function () {
        scheduleSuggestions(input.value.trim());
    });

    input.addEventListener("keydown", function (event) {
        if (event.key === "Escape") {
            event.preventDefault();
            closePanel();
            return;
        }

        if (event.key === "ArrowDown" || event.key === "ArrowUp") {
            if (panel.hidden) scheduleSuggestions(input.value.trim());
            else {
                event.preventDefault();
                setActiveItem(event.key === "ArrowDown" ? 1 : -1);
            }
            return;
        }

        if (event.key === "Enter" && !panel.hidden && activeItemIndex >= 0) {
            const activeItem = panel.querySelectorAll("[data-suggestion-item]")[activeItemIndex];
            if (activeItem) {
                event.preventDefault();
                activeItem.click();
            }
        }
    });

    form.addEventListener("submit", function () {
        addToHistory(input.value);
    });

    document.addEventListener("click", function (event) {
        if (!form.contains(event.target)) closePanel();
    });
});
