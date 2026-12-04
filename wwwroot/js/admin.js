
document.addEventListener("DOMContentLoaded", function () {
    const sidebar = document.getElementById("adminSidebar");
    const toggle = document.getElementById("sidebarToggle");
    const close = document.getElementById("sidebarClose");
    const overlay = document.getElementById("sidebarOverlay");

    function openSidebar() {
        sidebar?.classList.add("show");
        overlay?.classList.add("show");
    }

    function closeSidebar() {
        sidebar?.classList.remove("show");
        overlay?.classList.remove("show");
    }

    toggle?.addEventListener("click", openSidebar);
    close?.addEventListener("click", closeSidebar);
    overlay?.addEventListener("click", closeSidebar);

    // Tìm kiếm sách trong bảng
    const searchInput = document.getElementById("bookSearch");
    const tableRows = document.querySelectorAll("#bookTable tbody tr[data-book-row]");
    const resultCount = document.getElementById("searchResultCount");

    searchInput?.addEventListener("input", function () {
        const keyword = this.value.trim().toLocaleLowerCase("vi");
        let visibleCount = 0;

        tableRows.forEach(function (row) {
            const content = row.textContent.toLocaleLowerCase("vi");
            const matched = content.includes(keyword);

            row.style.display = matched ? "" : "none";

            if (matched) {
                visibleCount++;
            }
        });

        if (resultCount) {
            resultCount.textContent = visibleCount;
        }
    });
});
