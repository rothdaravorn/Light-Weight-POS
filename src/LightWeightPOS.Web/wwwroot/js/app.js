/* Borey Mart POS — shared interactions (no dependencies) */
(function () {
    "use strict";

    /* ---------------------------------------------------------------------
       Off-canvas sidebar (tablet / phone)
       --------------------------------------------------------------------- */
    var body = document.body;
    var sidebar = document.getElementById("app-sidebar");
    var toggles = document.querySelectorAll("[data-sidebar-toggle]");
    var closers = document.querySelectorAll("[data-sidebar-close]");
    var desktopQuery = window.matchMedia("(min-width: 1081px)");

    function isSidebarOpen() {
        return body.classList.contains("sidebar-open");
    }

    function syncSidebarInert() {
        if (!sidebar) {
            return;
        }

        if (desktopQuery.matches) {
            sidebar.removeAttribute("inert");
        } else {
            sidebar.toggleAttribute("inert", !isSidebarOpen());
        }
    }

    function setSidebar(open, restoreFocus) {
        if (!sidebar) {
            return;
        }

        body.classList.toggle("sidebar-open", open);
        toggles.forEach(function (button) {
            button.setAttribute("aria-expanded", open ? "true" : "false");
        });
        syncSidebarInert();

        if (open) {
            var firstLink = sidebar.querySelector("a, button");
            if (firstLink) {
                window.setTimeout(function () { firstLink.focus(); }, 60);
            }
        } else if (restoreFocus) {
            var toggle = document.querySelector("[data-sidebar-toggle]");
            if (toggle) {
                toggle.focus();
            }
        }
    }

    toggles.forEach(function (button) {
        button.addEventListener("click", function () {
            setSidebar(!isSidebarOpen(), false);
        });
    });

    closers.forEach(function (button) {
        button.addEventListener("click", function () {
            setSidebar(false, true);
        });
    });

    if (sidebar) {
        sidebar.addEventListener("click", function (event) {
            var link = event.target.closest("a");
            if (link && !desktopQuery.matches) {
                setSidebar(false, false);
            }
        });
    }

    document.addEventListener("keydown", function (event) {
        if (event.key === "Escape" && isSidebarOpen()) {
            setSidebar(false, true);
        }
    });

    if (desktopQuery.addEventListener) {
        desktopQuery.addEventListener("change", function () {
            if (desktopQuery.matches) {
                body.classList.remove("sidebar-open");
                toggles.forEach(function (button) { button.setAttribute("aria-expanded", "false"); });
            }
            syncSidebarInert();
        });
    }

    syncSidebarInert();

    /* ---------------------------------------------------------------------
       Dismissible flash messages
       --------------------------------------------------------------------- */
    document.addEventListener("click", function (event) {
        var dismiss = event.target.closest("[data-dismiss-alert]");
        if (!dismiss) {
            return;
        }

        var alert = dismiss.closest("[data-alert], .alert");
        if (alert) {
            alert.remove();
        }
    });

    /* ---------------------------------------------------------------------
       Confirmation for destructive forms
       --------------------------------------------------------------------- */
    document.addEventListener("submit", function (event) {
        var form = event.target;
        if (!(form instanceof HTMLFormElement)) {
            return;
        }

        var message = form.getAttribute("data-confirm");
        if (!message) {
            return;
        }

        if (!window.confirm(message)) {
            event.preventDefault();
            event.stopImmediatePropagation();
        }
    }, true);

    /* ---------------------------------------------------------------------
       Printing receipts
       --------------------------------------------------------------------- */
    document.addEventListener("click", function (event) {
        var trigger = event.target.closest("[data-print], [data-print-button]");
        if (!trigger) {
            return;
        }

        event.preventDefault();
        window.print();
    });

    if (body.getAttribute("data-auto-print") === "true") {
        window.addEventListener("load", function () {
            // Give the receipt layout and inline SVG icons a moment to settle before the dialog opens.
            window.setTimeout(function () { window.print(); }, 350);
        });
    }

    /* ---------------------------------------------------------------------
       Inventory adjustment preview
       --------------------------------------------------------------------- */
    var adjustForm = document.querySelector("[data-stock-adjust-form]");
    if (adjustForm) {
        var currentStock = Number(adjustForm.getAttribute("data-current-stock") || "0");
        var reorderThreshold = Number(adjustForm.getAttribute("data-reorder-threshold") || "0");
        var directionField = adjustForm.querySelector('[name="Direction"]');
        var quantityField = adjustForm.querySelector('[name="Quantity"]');
        var previewBox = adjustForm.querySelector(".stock-preview");
        var previewValue = document.getElementById("stock-preview");
        var previewNote = document.getElementById("stock-preview-note");

        var formatNumber = function (value) {
            return Number(value).toLocaleString("en-US");
        };

        var updateStockPreview = function () {
            if (!previewValue || !previewNote) {
                return;
            }

            var raw = quantityField ? quantityField.value.trim() : "";
            var quantity = Number(raw);
            var hasQuantity = raw !== "" && Number.isFinite(quantity) && quantity > 0;
            var isRemoval = directionField && directionField.value === "Remove";

            if (!hasQuantity) {
                previewValue.textContent = formatNumber(currentStock);
                previewNote.textContent = "Enter a quantity to preview the new stock level.";
                if (previewBox) {
                    previewBox.classList.remove("is-negative");
                }
                return;
            }

            quantity = Math.floor(quantity);
            var newStock = isRemoval ? currentStock - quantity : currentStock + quantity;
            previewValue.textContent = formatNumber(newStock);

            if (newStock < 0) {
                previewNote.textContent = "Cannot remove more than the " + formatNumber(currentStock) + " units currently on hand.";
                if (previewBox) {
                    previewBox.classList.add("is-negative");
                }
                return;
            }

            if (previewBox) {
                previewBox.classList.toggle("is-negative", false);
            }

            if (newStock === 0) {
                previewNote.textContent = "After saving: out of stock (reorder level " + formatNumber(reorderThreshold) + ").";
            } else if (newStock <= reorderThreshold) {
                previewNote.textContent = "After saving: low stock (reorder level " + formatNumber(reorderThreshold) + ").";
            } else {
                previewNote.textContent = "After saving: " + formatNumber(newStock) + " on hand, above the reorder level of " + formatNumber(reorderThreshold) + ".";
            }
        };

        if (directionField) {
            directionField.addEventListener("change", updateStockPreview);
        }

        if (quantityField) {
            quantityField.addEventListener("input", updateStockPreview);
        }

        updateStockPreview();
    }

    /* ---------------------------------------------------------------------
       Hide / show the navigation menu (remembered per device)
       --------------------------------------------------------------------- */
    var NAV_HIDDEN_KEY = "lwpos.nav.hidden";
    var navVisibilityToggle = document.querySelector("[data-nav-visibility]");
    var navVisibilityLabel = document.querySelector("[data-nav-visibility-label]");

    function applyNavVisibility(hidden) {
        body.classList.toggle("nav-hidden", hidden);
        if (hidden) {
            body.classList.remove("sidebar-open");
            toggles.forEach(function (button) { button.setAttribute("aria-expanded", "false"); });
        }
        if (navVisibilityToggle) {
            navVisibilityToggle.setAttribute("aria-expanded", hidden ? "false" : "true");
        }
        if (navVisibilityLabel) {
            navVisibilityLabel.textContent = hidden ? "Show menu" : "Hide menu";
        }
        syncSidebarInert();
    }

    var navHidden = false;
    try {
        navHidden = window.localStorage.getItem(NAV_HIDDEN_KEY) === "1";
    } catch (error) {
        navHidden = false;
    }
    applyNavVisibility(navHidden);

    if (navVisibilityToggle) {
        navVisibilityToggle.addEventListener("click", function () {
            navHidden = !navHidden;
            try {
                window.localStorage.setItem(NAV_HIDDEN_KEY, navHidden ? "1" : "0");
            } catch (error) {
                // Storage may be blocked; hiding still works for this page view.
            }
            applyNavVisibility(navHidden);
            if (!navHidden && !desktopQuery.matches) {
                setSidebar(true, false);
            }
        });
    }

    /* ---------------------------------------------------------------------
       Collapsible navigation sections (remembered per device)
       --------------------------------------------------------------------- */
    var NAV_KEY = "lwpos.nav.collapsed";
    var collapsedSections = [];
    try {
        var stored = window.localStorage.getItem(NAV_KEY);
        if (stored) {
            var parsed = JSON.parse(stored);
            if (Array.isArray(parsed)) {
                collapsedSections = parsed.filter(function (value) { return typeof value === "string"; });
            }
        }
    } catch (error) {
        collapsedSections = [];
    }

    function saveCollapsedSections() {
        try {
            window.localStorage.setItem(NAV_KEY, JSON.stringify(collapsedSections));
        } catch (error) {
            // Storage may be blocked; collapsing still works for this page view.
        }
    }

    function applySectionState(section, collapsed) {
        var toggle = section.querySelector("[data-nav-toggle]");
        var items = section.querySelector("[data-nav-items]");
        if (!toggle || !items) {
            return;
        }
        toggle.setAttribute("aria-expanded", collapsed ? "false" : "true");
        items.hidden = collapsed;
        section.classList.toggle("is-collapsed", collapsed);
    }

    document.querySelectorAll("[data-nav-section]").forEach(function (section) {
        var key = section.getAttribute("data-nav-section") || "";
        applySectionState(section, collapsedSections.indexOf(key) !== -1);

        var toggle = section.querySelector("[data-nav-toggle]");
        if (!toggle) {
            return;
        }
        toggle.addEventListener("click", function () {
            var isCollapsed = toggle.getAttribute("aria-expanded") === "false";
            var next = !isCollapsed;
            applySectionState(section, next);
            var index = collapsedSections.indexOf(key);
            if (next && index === -1) {
                collapsedSections.push(key);
            } else if (!next && index !== -1) {
                collapsedSections.splice(index, 1);
            }
            saveCollapsedSections();
        });
    });

    /* ---------------------------------------------------------------------
       Receipt number format live preview
       --------------------------------------------------------------------- */
    var formatInput = document.querySelector("[data-receipt-format-input]");
    var formatPreview = document.querySelector("[data-receipt-format-preview]");
    if (formatInput && formatPreview) {
        var prefixInput = document.getElementById("ReceiptPrefix");
        var updatePreview = function () {
            var template = (formatInput.value || "").trim() || "{PREFIX}-{DATE}-{SEQ:000000}";
            var prefix = ((prefixInput && prefixInput.value) || "BM").toUpperCase();
            var now = new Date();
            var yyyy = String(now.getFullYear());
            var mm = String(now.getMonth() + 1).padStart(2, "0");
            var dd = String(now.getDate()).padStart(2, "0");
            var result = template
                .replace(/\{PREFIX\}/g, prefix)
                .replace(/\{DATE:([^}]+)\}/g, function (_, fmt) {
                    return fmt.replace(/yyyy/g, yyyy).replace(/yy/g, yyyy.slice(-2)).replace(/MM/g, mm).replace(/dd/g, dd);
                })
                .replace(/\{DATE\}/g, yyyy + mm + dd)
                .replace(/\{SEQ(?::([0#]+))?\}/g, function (_, fmt) {
                    return "1".padStart(fmt ? fmt.length : 1, "0");
                });
            formatPreview.textContent = result.slice(0, 32);
        };
        formatInput.addEventListener("input", updatePreview);
        if (prefixInput) {
            prefixInput.addEventListener("input", updatePreview);
        }
        updatePreview();
    }
})();
