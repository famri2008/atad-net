(() => {
    const shell = document.querySelector(".app-shell");
    const sidebar = document.getElementById("appSidebar");
    const toggle = document.querySelector("[data-sidebar-toggle]");

    if (!shell || !sidebar || !toggle) return;

    const mobileQuery = window.matchMedia("(max-width: 991.98px)");

    const isOpen = () => mobileQuery.matches
        ? shell.classList.contains("sidebar-open")
        : !shell.classList.contains("sidebar-collapsed");

    const syncExpandedState = () => {
        toggle.setAttribute("aria-expanded", String(isOpen()));
    };

    toggle.addEventListener("click", () => {
        if (mobileQuery.matches) {
            shell.classList.toggle("sidebar-open");
        } else {
            shell.classList.toggle("sidebar-collapsed");
        }

        syncExpandedState();
    });

    sidebar.querySelectorAll(".sidebar-link").forEach(link => {
        link.addEventListener("click", () => {
            if (mobileQuery.matches) {
                shell.classList.remove("sidebar-open");
                syncExpandedState();
            }
        });
    });

    mobileQuery.addEventListener("change", () => {
        shell.classList.remove("sidebar-open", "sidebar-collapsed");
        syncExpandedState();
    });

    syncExpandedState();
})();
