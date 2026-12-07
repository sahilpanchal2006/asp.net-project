// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

(() => {
    document.querySelectorAll("[data-show-password]").forEach((checkbox) => {
        const inputs = checkbox.form.querySelectorAll("input[type=password], input[data-password]");
        inputs.forEach((input) => { input.dataset.password = "true"; });
        checkbox.addEventListener("change", () => {
            inputs.forEach((input) => { input.type = checkbox.checked ? "text" : "password"; });
        });
    });

    const serviceSelect = document.querySelector("#ServiceItemId");
    const projectMessage = document.querySelector("#Message");
    const customRequired = document.querySelector("#custom-project-required");
    if (serviceSelect && projectMessage && customRequired) {
        const updateCustomProjectRequirement = () => {
            const isCustom = serviceSelect.value === "0";
            projectMessage.required = isCustom;
            customRequired.classList.toggle("d-none", !isCustom);
        };

        serviceSelect.addEventListener("change", updateCustomProjectRequirement);
        updateCustomProjectRequirement();
    }

    const toolbar = document.querySelector("[data-portfolio]");
    if (toolbar) {
        const cards = Array.from(document.querySelectorAll("[data-portfolio-item]"));
        const filters = Array.from(toolbar.querySelectorAll("[data-portfolio-filter]"));
        const search = toolbar.querySelector("#portfolio-search");
        const count = document.querySelector("#portfolio-count");
        const emptyState = document.querySelector("#portfolio-empty");
        if (!search || !count || !emptyState) return;

        let activeCategory = "all";

        const updateResults = () => {
            const term = search.value.trim().toLocaleLowerCase();
            let visibleCount = 0;

            cards.forEach((card) => {
                const matchesCategory = activeCategory === "all" || card.dataset.category === activeCategory;
                const matchesSearch = (card.dataset.search || "").toLocaleLowerCase().includes(term);
                const isVisible = matchesCategory && matchesSearch;

                card.hidden = !isVisible;
                if (isVisible) visibleCount += 1;
            });

            count.textContent = visibleCount === cards.length
                ? `${visibleCount} ${visibleCount === 1 ? "project" : "projects"}`
                : `${visibleCount} of ${cards.length} projects`;
            emptyState.classList.toggle("d-none", visibleCount !== 0);
        };

        filters.forEach((filter) => {
            filter.addEventListener("click", () => {
                activeCategory = filter.dataset.portfolioFilter;
                filters.forEach((button) => {
                    const isActive = button === filter;
                    button.classList.toggle("active", isActive);
                    button.setAttribute("aria-pressed", String(isActive));
                });
                updateResults();
            });
        });

        search.addEventListener("input", updateResults);
        updateResults();
    }
})();
