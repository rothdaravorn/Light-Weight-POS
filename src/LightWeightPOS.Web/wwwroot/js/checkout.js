/* Borey Mart POS — Checkout screen.
   The browser only sends product ids, quantities, discount percent and payment details.
   Every price, discount, tax total, stock check, change amount and saved sale comes from the server. */
(function () {
    "use strict";

    var root = document.getElementById("pos-app");
    if (!root) {
        return;
    }

    /* ---------------------------------------------------------------------
       Configuration (rendered as data attributes by Checkout/Index.cshtml)
       --------------------------------------------------------------------- */
    function parseDecimal(value, fallback) {
        var n = Number(value);
        return Number.isFinite(n) ? n : fallback;
    }

    var config = {
        canDiscount: root.getAttribute("data-can-discount") === "true",
        maxDiscount: parseDecimal(root.getAttribute("data-max-discount"), 0),
        exchangeRate: Math.max(0.0001, parseDecimal(root.getAttribute("data-exchange-rate"), 4100)),
        taxRate: parseDecimal(root.getAttribute("data-tax-rate"), 0),
        khqrEnabled: root.getAttribute("data-khqr-enabled") === "true",
        cardConfigured: root.getAttribute("data-card-configured") === "true",
        storeName: root.getAttribute("data-store-name") || "Borey Mart"
    };

    /* ---------------------------------------------------------------------
       Element references
       --------------------------------------------------------------------- */
    function byId(id) { return document.getElementById(id); }

    var searchForm = byId("catalog-search-form");
    var searchInput = byId("product-search");
    var clearSearchBtn = byId("clear-search");
    var refreshCatalogBtn = byId("refresh-catalog");
    var catalogStatus = byId("catalog-status");
    var productGrid = byId("product-grid");
    var catalogEmpty = byId("catalog-empty");
    var catalogEmptyTitle = byId("catalog-empty-title");
    var catalogEmptyText = byId("catalog-empty-text");
    var categoryChips = Array.prototype.slice.call(document.querySelectorAll(".category-chips [data-category]"));
    var branchSelect = byId("checkout-branch");

    var cartLines = byId("cart-lines");
    var cartEmpty = byId("cart-empty");
    var cartTabs = byId("cart-tabs");
    var cartCount = byId("cart-count");
    var clearCartBtn = byId("clear-cart");
    var cartMessage = byId("cart-message");
    var cartMessageText = byId("cart-message-text");
    var cartSummary = byId("cart-summary");
    var summarySubtotal = byId("summary-subtotal");
    var summaryDiscount = byId("summary-discount");
    var summaryTax = byId("summary-tax");
    var summaryTaxRow = byId("summary-tax-row");
    var summaryTaxRate = byId("summary-tax-rate");
    var summaryTotalUsd = byId("summary-total-usd");
    var summaryTotalKhr = byId("summary-total-khr");
    var discountInput = byId("discount-input");

    var paymentPanel = byId("payment-panel");
    var methodButtons = Array.prototype.slice.call(document.querySelectorAll(".pay-method[data-method]"));
    var cashPanel = byId("payment-cash");
    var qrPanel = byId("payment-khqr");
    var cardPanel = byId("payment-card");

    var cashCurrencyButtons = Array.prototype.slice.call(document.querySelectorAll("[data-cash-currency]"));
    var cashTendered = byId("cash-tendered");
    var cashTenderedLabel = byId("cash-tendered-label");
    var cashTenderPrefix = byId("cash-tender-prefix");
    var cashTenderSuffix = byId("cash-tender-suffix");
    var quickTender = byId("cash-quick-buttons");
    var cashChange = byId("cash-change");
    var cashChangeUsdNote = byId("cash-change-usd-note");
    var cashShortage = byId("cash-shortage");
    var changeBox = document.querySelector(".change-box");
    var tenderField = document.querySelector(".tender-field");

    var qrCurrencyButtons = Array.prototype.slice.call(document.querySelectorAll("[data-qr-currency]"));
    var khqrGenerate = byId("khqr-generate");
    var khqrGenerateLabel = byId("khqr-generate-label");
    var khqrPreviewNote = byId("khqr-preview-note");

    var cardReference = byId("card-reference");
    var cardError = byId("card-error");

    var completeBtn = byId("complete-sale");
    var completeLabel = byId("complete-label");
    var completeTotal = byId("complete-total");

    var qrDialog = byId("qr-dialog");
    var qrImage = byId("qr-image");
    var qrAmount = byId("qr-amount");
    var qrBill = byId("qr-bill");
    var qrExpiry = byId("qr-expiry");
    var qrCountdown = byId("qr-countdown");
    var qrPayload = byId("qr-payload");
    var qrError = byId("qr-error");
    var qrErrorText = byId("qr-error-text");
    var qrConfirm = byId("qr-confirm");
    var qrConfirmLabel = byId("qr-confirm-label");

    var successDialog = byId("success-dialog");
    var successReceipt = byId("success-receipt");
    var successTotal = byId("success-total");
    var successMethod = byId("success-method");
    var successTenderedRow = byId("success-tendered-row");
    var successTenderedLabel = byId("success-tendered-label");
    var successTendered = byId("success-tendered");
    var successChangeRow = byId("success-change-row");
    var successChange = byId("success-change");
    var successReceiptLink = byId("success-receipt-link");
    var successNew = byId("success-new");

    /* ---------------------------------------------------------------------
       State
       --------------------------------------------------------------------- */
    var state = {
        cart: new Map(),
        quote: null,
        quotedKey: null,
        quoteLoading: false,
        discountPercent: 0,
        method: "Cash",
        cashCurrency: "Khr",
        qrCurrency: "Khr",
        qrPreview: null,
        qrGenerating: false,
        qrSeq: 0,
        checkoutToken: null,
        busy: false,
        catalog: { products: [], searchTerm: null },
        categoryId: "",
        branchId: root.getAttribute("data-branch-id") || (branchSelect ? branchSelect.value : ""),
        search: "",
        catalogSeq: 0,
        quoteSeq: 0,
        loadError: false,
        qrExpiredNotified: false,
        qrTimer: null,
        searchTimer: null,
        carts: null,
        activeCartId: 1,
        nextCartId: 2
    };

    /* Multiple open carts: each has its own cart lines and order discount. */
    state.carts = [{ id: 1, label: "Sale 1", cart: state.cart, discountPercent: 0 }];
    state.activeCartId = 1;

    function activeCartEntry() {
        for (var i = 0; i < state.carts.length; i++) {
            if (state.carts[i].id === state.activeCartId) {
                return state.carts[i];
            }
        }
        return state.carts[0];
    }

    function saveActiveCartState() {
        var entry = activeCartEntry();
        if (entry) {
            entry.cart = state.cart;
            entry.discountPercent = state.discountPercent;
        }
    }

    function renderCartTabs() {
        if (!cartTabs) {
            return;
        }
        cartTabs.textContent = "";
        state.carts.forEach(function (entry) {
            var isActive = entry.id === state.activeCartId;
            var tab = document.createElement("div");
            tab.className = "cart-tab" + (isActive ? " is-active" : "");
            tab.setAttribute("data-cart-tab", String(entry.id));

            var select = document.createElement("button");
            select.type = "button";
            select.className = "cart-tab-select";
            select.setAttribute("role", "tab");
            select.setAttribute("aria-selected", isActive ? "true" : "false");
            select.setAttribute("data-switch-cart", String(entry.id));
            var qty = 0;
            entry.cart.forEach(function (line) { qty += line.quantity; });
            select.textContent = entry.label + (qty > 0 ? " · " + qty : "");
            tab.appendChild(select);

            if (state.carts.length > 1) {
                var close = document.createElement("button");
                close.type = "button";
                close.className = "cart-tab-close";
                close.setAttribute("data-close-cart", String(entry.id));
                close.setAttribute("aria-label", "Close " + entry.label);
                close.appendChild(createIcon("close"));
                tab.appendChild(close);
            }

            cartTabs.appendChild(tab);
        });

        var add = document.createElement("button");
        add.type = "button";
        add.className = "cart-tab-add";
        add.setAttribute("data-add-cart", "");
        add.setAttribute("aria-label", "Start a new cart for another customer");
        add.appendChild(createIcon("plus"));
        add.appendChild(document.createTextNode(" New cart"));
        cartTabs.appendChild(add);
    }

    function switchToCart(id) {
        if (state.busy || id === state.activeCartId) {
            return;
        }
        var target = null;
        for (var i = 0; i < state.carts.length; i++) {
            if (state.carts[i].id === id) {
                target = state.carts[i];
                break;
            }
        }
        if (!target) {
            return;
        }

        saveActiveCartState();
        state.quoteSeq++;
        state.activeCartId = id;
        state.cart = target.cart;
        state.discountPercent = target.discountPercent;
        state.quote = null;
        state.quotedKey = null;
        state.quoteLoading = false;
        state.checkoutToken = null;
        clearQrPreview();
        hideMessage();
        if (discountInput) {
            discountInput.value = String(state.discountPercent);
            discountInput.classList.remove("is-invalid");
        }

        renderCartTabs();
        renderCart();
        renderQuote();
        renderCatalog();
        if (state.cart.size > 0) {
            requestQuote();
        }
        searchInput.focus();
    }

    function addCart() {
        if (state.busy) {
            return;
        }
        saveActiveCartState();
        var nextNumber = state.nextCartId++;
        var entry = { id: nextNumber, label: "Sale " + nextNumber, cart: new Map(), discountPercent: 0 };
        state.carts.push(entry);
        state.activeCartId = entry.id;
        state.cart = entry.cart;
        state.discountPercent = 0;
        state.quote = null;
        state.quotedKey = null;
        state.checkoutToken = null;
        clearQrPreview();
        hideMessage();
        if (discountInput) {
            discountInput.value = "0";
            discountInput.classList.remove("is-invalid");
        }
        renderCartTabs();
        renderCart();
        renderQuote();
        renderCatalog();
        searchInput.focus();
    }

    function closeCart(id) {
        if (state.busy || state.carts.length <= 1) {
            return;
        }
        saveActiveCartState();
        var index = state.carts.findIndex(function (entry) { return entry.id === id; });
        if (index === -1) {
            return;
        }
        state.carts.splice(index, 1);
        if (id === state.activeCartId) {
            var next = state.carts[Math.min(index, state.carts.length - 1)];
            state.activeCartId = next.id;
            state.cart = next.cart;
            state.discountPercent = next.discountPercent;
            state.quote = null;
            state.quotedKey = null;
            state.checkoutToken = null;
            clearQrPreview();
            if (discountInput) {
                discountInput.value = String(state.discountPercent);
            }
            renderCart();
            renderQuote();
            if (state.cart.size > 0) {
                requestQuote();
            }
        }
        renderCartTabs();
        renderCatalog();
    }

    if (cartTabs) {
        cartTabs.addEventListener("click", function (event) {
            var addBtn = event.target.closest("[data-add-cart]");
            if (addBtn) {
                addCart();
                return;
            }
            var closeBtn = event.target.closest("[data-close-cart]");
            if (closeBtn) {
                closeCart(Number(closeBtn.getAttribute("data-close-cart")));
                return;
            }
            var switchBtn = event.target.closest("[data-switch-cart]");
            if (switchBtn) {
                switchToCart(Number(switchBtn.getAttribute("data-switch-cart")));
            }
        });
    }

    /* ---------------------------------------------------------------------
       Small utilities
       --------------------------------------------------------------------- */
    function round2(n) {
        return Math.round((Number(n) + Number.EPSILON) * 100) / 100;
    }

    function formatNumber(n) {
        return Number(n).toLocaleString("en-US");
    }

    function formatUsd(value) {
        var n = round2(Number(value) || 0);
        var sign = n < 0 ? "-" : "";
        return sign + "$" + Math.abs(n).toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function formatKhr(value) {
        var n = Math.round(Number(value) || 0);
        var sign = n < 0 ? "-" : "";
        return sign + Math.abs(n).toLocaleString("en-US") + " KHR";
    }

    function formatMoney(value, currency) {
        return currency === "Khr" ? formatKhr(value) : formatUsd(value);
    }

    function formatPercent(value) {
        return Number(value).toLocaleString("en-US", { maximumFractionDigits: 2 });
    }

    function methodLabel(method) {
        return method === "Khqr" ? "KHQR" : method;
    }

    function parseAmount(raw) {
        var text = String(raw == null ? "" : raw).trim().replace(/,/g, "");
        if (text === "") {
            return null;
        }
        var n = Number(text);
        return Number.isFinite(n) ? n : null;
    }

    function createIcon(name) {
        var svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
        svg.setAttribute("class", "icon");
        svg.setAttribute("aria-hidden", "true");
        svg.setAttribute("focusable", "false");
        var use = document.createElementNS("http://www.w3.org/2000/svg", "use");
        use.setAttribute("href", "#icon-" + name);
        svg.appendChild(use);
        return svg;
    }

    function el(tag, className, text) {
        var node = document.createElement(tag);
        if (className) {
            node.className = className;
        }
        if (text != null) {
            node.textContent = text;
        }
        return node;
    }

    function createUuid() {
        if (window.crypto && typeof window.crypto.randomUUID === "function") {
            return window.crypto.randomUUID();
        }
        var bytes = new Uint8Array(16);
        if (window.crypto && typeof window.crypto.getRandomValues === "function") {
            window.crypto.getRandomValues(bytes);
        } else {
            for (var i = 0; i < 16; i++) {
                bytes[i] = Math.floor(Math.random() * 256);
            }
        }
        bytes[6] = (bytes[6] & 0x0f) | 0x40;
        bytes[8] = (bytes[8] & 0x3f) | 0x80;
        var hex = Array.prototype.map.call(bytes, function (b) { return b.toString(16).padStart(2, "0"); }).join("");
        return hex.slice(0, 8) + "-" + hex.slice(8, 12) + "-" + hex.slice(12, 16) + "-" + hex.slice(16, 20) + "-" + hex.slice(20);
    }

    function computeStockStatus(stock, reorder) {
        if (stock <= 0) {
            return "out";
        }
        return stock <= reorder ? "low" : "ok";
    }

    function safeJson(response) {
        return response.json().catch(function () { return null; });
    }

    function getAntiforgeryToken() {
        var input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : "";
    }

    function redirectToLogin() {
        var returnUrl = window.location.pathname + window.location.search;
        window.location.assign("/Account/Login?returnUrl=" + encodeURIComponent(returnUrl));
    }

    function apiPost(url, body) {
        return fetch(url, {
            method: "POST",
            credentials: "same-origin",
            headers: {
                "Content-Type": "application/json",
                "Accept": "application/json",
                "RequestVerificationToken": getAntiforgeryToken()
            },
            body: JSON.stringify(body)
        });
    }

    function extractErrors(data, response) {
        var out = [];
        function push(message) {
            var text = String(message == null ? "" : message).trim();
            if (text && out.indexOf(text) < 0) {
                out.push(text);
            }
        }

        if (data && data.errors && typeof data.errors === "object") {
            Object.keys(data.errors).forEach(function (key) {
                var value = data.errors[key];
                (Array.isArray(value) ? value : [value]).forEach(push);
            });
        }

        if (out.length === 0 && data) {
            push(data.detail);
            var title = data.title;
            if (title && title !== "One or more validation errors occurred." && title !== "Checkout could not be completed.") {
                push(title);
            }
        }

        if (out.length === 0) {
            if (response.status === 400) {
                push("Some details were missing or invalid. Review the cart and payment details.");
            } else if (response.status === 403) {
                push("Your role does not allow that action.");
            } else if (response.status === 409) {
                push("The sale changed while it was being saved. Review the cart and try again.");
            } else {
                push("The request could not be completed. Please try again.");
            }
        }

        return out;
    }

    /* ---------------------------------------------------------------------
       Messages
       --------------------------------------------------------------------- */
    function showMessage(text) {
        cartMessageText.textContent = text;
        cartMessage.hidden = false;
    }

    function hideMessage() {
        cartMessageText.textContent = "";
        cartMessage.hidden = true;
    }

    function hideCardError() {
        if (!cardError) {
            return;
        }
        cardError.textContent = "";
        cardError.hidden = true;
        if (cardReference) {
            cardReference.classList.remove("is-invalid");
            cardReference.removeAttribute("aria-invalid");
        }
    }

    function showCardError(text) {
        if (!cardError || !cardReference) {
            return;
        }
        cardError.textContent = text;
        cardError.hidden = false;
        cardReference.classList.add("is-invalid");
        cardReference.setAttribute("aria-invalid", "true");
    }

    function showQrError(text) {
        qrErrorText.textContent = text;
        qrError.hidden = false;
    }

    function hideQrError() {
        qrErrorText.textContent = "";
        qrError.hidden = true;
    }

    /* ---------------------------------------------------------------------
       Dialogs
       --------------------------------------------------------------------- */
    function openDialog(dialog) {
        if (!dialog) {
            return;
        }
        if (typeof dialog.showModal === "function") {
            if (!dialog.open) {
                dialog.showModal();
            }
        } else {
            dialog.setAttribute("open", "");
        }
    }

    function closeDialog(dialog) {
        if (!dialog) {
            return;
        }
        if (typeof dialog.close === "function" && dialog.open) {
            dialog.close();
        } else {
            dialog.removeAttribute("open");
        }
    }

    Array.prototype.forEach.call(document.querySelectorAll("[data-close-dialog]"), function (button) {
        button.addEventListener("click", function () {
            var dialog = byId(button.getAttribute("data-close-dialog"));
            closeDialog(dialog);
        });
    });

    [qrDialog, successDialog].forEach(function (dialog) {
        if (!dialog) {
            return;
        }
        dialog.addEventListener("click", function (event) {
            if (event.target === dialog && !(dialog === qrDialog && state.busy)) {
                closeDialog(dialog);
            }
        });
    });

    if (qrDialog) {
        qrDialog.addEventListener("cancel", function (event) {
            if (state.busy) {
                event.preventDefault();
            }
        });
    }

    /* ---------------------------------------------------------------------
       Cart helpers
       --------------------------------------------------------------------- */
    function itemsPayload() {
        var items = [];
        state.cart.forEach(function (line, productId) {
            items.push({ productId: productId, quantity: line.quantity });
        });
        return items;
    }

    function branchIdPayload() {
        return state.branchId ? Number(state.branchId) : null;
    }

    function currentKey() {
        return JSON.stringify([itemsPayload(), state.discountPercent, state.branchId]);
    }

    function invalidateSaleState() {
        // A new cart / discount / payment choice is a new sale attempt: use a fresh idempotency token.
        state.checkoutToken = null;
        clearQrPreview();
    }

    function totalUnits() {
        var total = 0;
        state.cart.forEach(function (line) { total += line.quantity; });
        return total;
    }

    /* ---------------------------------------------------------------------
       Catalogue loading and rendering
       --------------------------------------------------------------------- */
    function updateClearButton() {
        if (clearSearchBtn) {
            clearSearchBtn.hidden = searchInput.value.length === 0;
        }
    }

    function setActiveCategory(categoryId) {
        state.categoryId = categoryId;
        categoryChips.forEach(function (chip) {
            var isActive = (chip.getAttribute("data-category") || "") === categoryId;
            chip.classList.toggle("is-active", isActive);
            chip.setAttribute("aria-pressed", isActive ? "true" : "false");
        });
    }

    function buildCatalogUrl() {
        var params = new URLSearchParams();
        var term = state.search.trim();
        if (term) {
            // Scanning/searching always looks across the whole catalogue, not just the selected category.
            params.set("search", term);
        } else if (state.categoryId) {
            params.set("categoryId", state.categoryId);
        }
        if (state.branchId) {
            params.set("branchId", state.branchId);
        }
        var qs = params.toString();
        return "/api/catalog" + (qs ? "?" + qs : "");
    }

    function syncCartProductsFromCatalog(products) {
        state.cart.forEach(function (line, productId) {
            var fresh = products.find(function (p) { return p.id === productId; });
            if (fresh) {
                line.product = fresh;
            }
        });
    }

    async function loadCatalog() {
        var seq = ++state.catalogSeq;
        var term = state.search.trim();
        var hadError = state.loadError;
        state.loadError = false;

        if (productGrid) {
            productGrid.setAttribute("aria-busy", "true");
        }
        if (refreshCatalogBtn) {
            refreshCatalogBtn.classList.add("is-spinning");
        }
        if (catalogStatus && (state.catalog.products.length === 0 || hadError)) {
            catalogStatus.classList.remove("is-error");
            catalogStatus.textContent = term ? "Searching products…" : "Loading products…";
        }
        if (catalogEmpty && !hadError) {
            catalogEmpty.hidden = true;
        }

        try {
            var response = await fetch(buildCatalogUrl(), {
                method: "GET",
                credentials: "same-origin",
                headers: { "Accept": "application/json" },
                cache: "no-store"
            });

            if (seq !== state.catalogSeq) {
                return null;
            }

            if (response.status === 401) {
                redirectToLogin();
                return null;
            }

            if (!response.ok) {
                throw new Error("Catalog request failed with " + response.status);
            }

            var data = await response.json();
            if (seq !== state.catalogSeq) {
                return null;
            }

            state.catalog.products = Array.isArray(data.products) ? data.products : [];
            state.catalog.searchTerm = term;
            state.loadError = false;

            // Refresh stock/price on cart lines when we loaded the whole, unfiltered catalogue.
            if (!term && !state.categoryId) {
                syncCartProductsFromCatalog(state.catalog.products);
                renderCart();
                renderQuote();
            }

            renderCatalog();
            return state.catalog.products;
        } catch (err) {
            if (seq !== state.catalogSeq) {
                return null;
            }
            state.loadError = true;
            state.catalog.products = [];
            state.catalog.searchTerm = term;
            renderCatalog();
            return null;
        } finally {
            if (seq === state.catalogSeq) {
                if (productGrid) {
                    productGrid.setAttribute("aria-busy", "false");
                }
                if (refreshCatalogBtn) {
                    refreshCatalogBtn.classList.remove("is-spinning");
                }
            }
        }
    }

    function renderCatalog() {
        var products = state.catalog.products || [];
        var term = state.search.trim();
        var emptyTitle = "No products found";
        var emptyText = "Try a different search or category.";

        productGrid.textContent = "";

        if (state.loadError) {
            catalogStatus.classList.add("is-error");
            catalogStatus.textContent = "Couldn't load products. Check your connection and try the refresh button.";
            emptyTitle = "Couldn't load products";
            emptyText = "Check your connection, then press the refresh button next to the search box.";
        } else {
            catalogStatus.classList.remove("is-error");
            var categoryName = "";
            if (!term && state.categoryId) {
                var activeChip = categoryChips.find(function (chip) {
                    return (chip.getAttribute("data-category") || "") === state.categoryId;
                });
                categoryName = activeChip ? activeChip.textContent.trim() : "";
            }
            var label = products.length === 1 ? "product" : "products";
            if (term) {
                catalogStatus.textContent = products.length + " " + label + " matching “" + term + "”";
            } else if (categoryName) {
                catalogStatus.textContent = products.length + " " + label + " in " + categoryName;
            } else {
                catalogStatus.textContent = products.length + " " + label + " available";
            }

            if (term) {
                emptyTitle = "No matches for “" + term + "”";
                emptyText = "Check the spelling, scan the barcode again, or choose another category.";
            } else if (categoryName) {
                emptyTitle = "No products in " + categoryName;
                emptyText = "Try another category or add products on the Products page.";
            } else {
                emptyTitle = "No products available";
                emptyText = "There are no active products yet. Add or reactivate products to start selling.";
            }
        }

        if (!state.loadError && products.length > 0) {
            var fragment = document.createDocumentFragment();
            products.forEach(function (product) {
                fragment.appendChild(buildProductCard(product));
            });
            productGrid.appendChild(fragment);
        }

        if (catalogEmpty) {
            catalogEmpty.hidden = !state.loadError && products.length > 0;
        }
        if (catalogEmptyTitle) {
            catalogEmptyTitle.textContent = emptyTitle;
        }
        if (catalogEmptyText) {
            catalogEmptyText.textContent = emptyText;
        }
    }

    function buildProductCard(product) {
        var stock = Number(product.stockQuantity) || 0;
        var status = product.stockStatus || computeStockStatus(stock, product.reorderThreshold);
        var inCart = state.cart.get(product.id);
        var inCartQty = inCart ? inCart.quantity : 0;

        var button = document.createElement("button");
        button.type = "button";
        button.className = "product-card";
        button.setAttribute("data-product-id", String(product.id));
        if (status === "out" || stock <= 0) {
            button.classList.add("is-out");
            button.disabled = true;
        }
        if (status === "low") {
            button.classList.add("is-low");
        }
        if (inCartQty > 0) {
            button.classList.add("is-in-cart");
        }
        button.title = product.name + " — " + product.sku + " / " + product.barcode;
        button.setAttribute("aria-label",
            product.name + ", " + formatKhr(product.unitPriceKhr) + ", " +
            (stock <= 0 ? "out of stock" : stock + " in stock") +
            (inCartQty > 0 ? ", " + inCartQty + " in cart" : ""));

        var media = el("span", "product-media");
        if (product.imageUrl) {
            var img = document.createElement("img");
            img.src = product.imageUrl;
            img.alt = "";
            img.loading = "lazy";
            img.width = 96;
            img.height = 96;
            media.appendChild(img);
        } else {
            media.appendChild(createIcon("box"));
        }
        button.appendChild(media);

        var top = el("span", "product-card-top");
        top.appendChild(el("span", "product-cat", product.categoryName));
        if (inCartQty > 0) {
            top.appendChild(el("span", "product-qty", "×" + inCartQty));
        }

        var name = el("span", "product-name", product.name);
        var sku = el("span", "product-sku", product.sku);

        var prices = el("span", "product-prices");
        prices.appendChild(el("span", "product-price-khr", formatKhr(product.unitPriceKhr)));
        prices.appendChild(el("span", "product-price-usd", "≈ " + formatUsd(product.unitPriceUsd)));

        var foot = el("span", "product-foot");
        var stockText;
        if (stock <= 0) {
            stockText = "Out of stock";
        } else if (status === "low") {
            stockText = "Low · " + formatNumber(stock) + " left";
        } else {
            stockText = formatNumber(stock) + " in stock";
        }
        var stockEl = el("span", "product-stock" + (status === "low" ? " is-low" : status === "out" ? " is-out" : ""), stockText);
        var addEl = el("span", "product-add");
        addEl.appendChild(createIcon(stock <= 0 ? "close" : "plus"));
        foot.appendChild(stockEl);
        foot.appendChild(addEl);

        button.appendChild(top);
        button.appendChild(name);
        button.appendChild(sku);
        button.appendChild(prices);
        button.appendChild(foot);
        return button;
    }

    productGrid.addEventListener("click", function (event) {
        var card = event.target.closest(".product-card");
        if (!card || card.disabled) {
            return;
        }
        var productId = Number(card.getAttribute("data-product-id"));
        var product = state.catalog.products.find(function (p) { return p.id === productId; });
        if (product) {
            addToCart(product);
        }
    });

    function clearSearchAndReload() {
        searchInput.value = "";
        state.search = "";
        updateClearButton();
        return loadCatalog();
    }

    async function handleSearchSubmit() {
        window.clearTimeout(state.searchTimer);
        var term = searchInput.value.trim();
        state.search = term;
        updateClearButton();

        if (!term) {
            await loadCatalog();
            return;
        }

        var products = state.catalog.products;
        if (state.catalog.searchTerm !== term || state.loadError) {
            products = await loadCatalog();
            if (!products) {
                return;
            }
        }

        var lower = term.toLowerCase();
        var exact = products.find(function (p) {
            return String(p.barcode).toLowerCase() === lower || String(p.sku).toLowerCase() === lower;
        });

        if (exact) {
            var added = addToCart(exact);
            if (added) {
                searchInput.value = "";
                state.search = "";
                updateClearButton();
                await loadCatalog();
            }
            searchInput.focus();
        }
    }

    searchInput.addEventListener("input", function () {
        updateClearButton();
        window.clearTimeout(state.searchTimer);
        state.searchTimer = window.setTimeout(function () {
            state.search = searchInput.value;
            loadCatalog();
        }, 220);
    });

    searchForm.addEventListener("submit", function (event) {
        event.preventDefault();
        handleSearchSubmit();
    });

    clearSearchBtn.addEventListener("click", function () {
        window.clearTimeout(state.searchTimer);
        state.search = "";
        clearSearchAndReload();
        searchInput.focus();
    });

    refreshCatalogBtn.addEventListener("click", function () {
        loadCatalog();
    });

    categoryChips.forEach(function (chip) {
        chip.addEventListener("click", function () {
            var categoryId = chip.getAttribute("data-category") || "";
            window.clearTimeout(state.searchTimer);
            state.search = "";
            if (searchInput.value) {
                searchInput.value = "";
            }
            updateClearButton();
            setActiveCategory(categoryId);
            loadCatalog();
        });
    });

    /* ---------------------------------------------------------------------
       Cart mutations
       --------------------------------------------------------------------- */
    function addToCart(product) {
        if (state.busy || !product) {
            return false;
        }

        var stock = Number(product.stockQuantity) || 0;
        if (stock <= 0) {
            showMessage("“" + product.name + "” is out of stock.");
            return false;
        }

        var existing = state.cart.get(product.id);
        var currentQty = existing ? existing.quantity : 0;
        if (currentQty + 1 > stock) {
            showMessage(stock === 1
                ? "Only 1 × “" + product.name + "” is in stock."
                : "Only " + stock + " × “" + product.name + "” are in stock.");
            return false;
        }

        state.cart.set(product.id, { product: product, quantity: currentQty + 1 });
        invalidateSaleState();
        hideMessage();
        renderCart();
        renderCatalog();
        updateQuoteLoadingUi();
        requestQuote();
        return true;
    }

    function changeQty(productId, nextQty) {
        if (state.busy) {
            return;
        }

        var line = state.cart.get(productId);
        if (!line) {
            return;
        }

        if (!Number.isFinite(nextQty)) {
            renderCart();
            return;
        }

        nextQty = Math.trunc(nextQty);
        if (nextQty <= 0) {
            removeLine(productId);
            return;
        }

        var stock = Number(line.product.stockQuantity) || 0;
        if (nextQty > stock) {
            nextQty = stock;
            showMessage(stock === 1
                ? "Only 1 × “" + line.product.name + "” is in stock."
                : "Only " + stock + " × “" + line.product.name + "” are in stock.");
        } else {
            hideMessage();
        }

        if (nextQty === line.quantity) {
            renderCart();
            return;
        }

        line.quantity = nextQty;
        invalidateSaleState();
        renderCart();
        renderCatalog();
        updateQuoteLoadingUi();
        requestQuote();
    }

    function removeLine(productId) {
        if (state.busy) {
            return;
        }

        if (!state.cart.delete(productId)) {
            return;
        }

        invalidateSaleState();
        hideMessage();

        if (state.cart.size === 0) {
            // Abandon any in-flight quote for the old cart.
            state.quoteSeq++;
            state.quote = null;
            state.quotedKey = null;
            state.quoteLoading = false;
            renderCart();
            renderQuote();
            renderCatalog();
            return;
        }

        renderCart();
        renderCatalog();
        updateQuoteLoadingUi();
        requestQuote();
    }

    cartLines.addEventListener("click", function (event) {
        var button = event.target.closest("button");
        if (!button || button.disabled) {
            return;
        }

        var lineEl = button.closest(".cart-line");
        if (!lineEl) {
            return;
        }

        var productId = Number(lineEl.getAttribute("data-product-id"));
        var line = state.cart.get(productId);
        if (!line) {
            return;
        }

        if (button.classList.contains("qty-minus")) {
            changeQty(productId, line.quantity - 1);
        } else if (button.classList.contains("qty-plus")) {
            changeQty(productId, line.quantity + 1);
        } else if (button.classList.contains("line-remove")) {
            removeLine(productId);
        }
    });

    cartLines.addEventListener("change", function (event) {
        var input = event.target;
        if (!input.classList.contains("qty-input")) {
            return;
        }

        var lineEl = input.closest(".cart-line");
        if (!lineEl) {
            return;
        }

        var productId = Number(lineEl.getAttribute("data-product-id"));
        var raw = input.value.trim();
        if (raw === "") {
            renderCart();
            return;
        }

        changeQty(productId, parseInt(raw, 10));
    });

    cartLines.addEventListener("keydown", function (event) {
        if (event.key === "Enter" && event.target.classList.contains("qty-input")) {
            event.preventDefault();
            event.target.blur();
        }
    });

    clearCartBtn.addEventListener("click", function () {
        if (state.busy || state.cart.size === 0) {
            return;
        }

        state.quoteSeq++;
        state.cart.clear();
        state.discountPercent = 0;
        saveActiveCartState();
        state.quote = null;
        state.quotedKey = null;
        state.quoteLoading = false;
        if (discountInput) {
            discountInput.value = "0";
            discountInput.classList.remove("is-invalid");
        }
        invalidateSaleState();
        hideMessage();
        renderCart();
        renderQuote();
        renderCatalog();
        searchInput.focus();
    });

    function renderCart() {
        var hasItems = state.cart.size > 0;
        renderCartTabs();
        cartEmpty.hidden = hasItems;
        cartSummary.hidden = !hasItems;
        paymentPanel.hidden = !hasItems;
        clearCartBtn.disabled = !hasItems || state.busy;
        cartCount.textContent = totalUnits() + (totalUnits() === 1 ? " item" : " items");

        // Preserve focus + caret inside a qty input while the cashier types, when possible.
        var active = document.activeElement;
        var activeProductId = null;
        if (active && active.classList && active.classList.contains("qty-input")) {
            var activeLine = active.closest(".cart-line");
            activeProductId = activeLine ? activeLine.getAttribute("data-product-id") : null;
        }

        cartLines.textContent = "";
        if (!hasItems) {
            return;
        }

        var freshQuote = isQuoteFresh() ? state.quote : null;
        var quoteLines = new Map();
        if (freshQuote) {
            freshQuote.items.forEach(function (item) { quoteLines.set(item.productId, item); });
        }

        var fragment = document.createDocumentFragment();
        state.cart.forEach(function (line, productId) {
            fragment.appendChild(buildCartLine(line, quoteLines.get(productId)));
        });
        cartLines.appendChild(fragment);

        if (activeProductId) {
            var newInput = cartLines.querySelector('.cart-line[data-product-id="' + activeProductId + '"] .qty-input');
            if (newInput) {
                newInput.focus();
                var length = newInput.value.length;
                try {
                    newInput.setSelectionRange(length, length);
                } catch (e) { /* number inputs may not support selection ranges */ }
            }
        }
    }

    function buildCartLine(line, quoteItem) {
        var product = line.product;
        var stock = Number(product.stockQuantity) || 0;
        var unitPrice = quoteItem ? quoteItem.unitPriceKhr : product.unitPriceKhr;
        var lineTotal = quoteItem ? quoteItem.lineTotalKhr : Math.round(unitPrice * line.quantity);

        var li = el("li", "cart-line");
        li.setAttribute("data-product-id", String(product.id));

        var body = el("div", "cart-line-body");
        body.appendChild(el("div", "cart-line-name", product.name));
        body.appendChild(el("div", "cart-line-sku", product.sku + (product.isTaxable ? "" : " · tax exempt")));
        body.appendChild(el("div", "cart-line-unit", formatKhr(unitPrice) + " each"));

        var controls = el("div", "cart-line-controls");
        var stepper = el("div", "qty-stepper");

        var minus = document.createElement("button");
        minus.type = "button";
        minus.className = "qty-btn qty-minus";
        minus.setAttribute("aria-label", "Decrease quantity of " + product.name);
        minus.disabled = line.quantity <= 1 || state.busy;
        minus.appendChild(createIcon("minus"));

        var input = document.createElement("input");
        input.type = "number";
        input.className = "qty-input";
        input.min = "1";
        input.max = String(Math.max(stock, 1));
        input.step = "1";
        input.inputMode = "numeric";
        input.value = String(line.quantity);
        input.setAttribute("aria-label", "Quantity of " + product.name);

        var plus = document.createElement("button");
        plus.type = "button";
        plus.className = "qty-btn qty-plus";
        plus.setAttribute("aria-label", "Increase quantity of " + product.name);
        plus.disabled = line.quantity >= stock || state.busy;
        plus.appendChild(createIcon("plus"));

        stepper.appendChild(minus);
        stepper.appendChild(input);
        stepper.appendChild(plus);
        controls.appendChild(stepper);
        body.appendChild(controls);
        li.appendChild(body);

        var side = el("div");
        side.appendChild(el("div", "cart-line-total", formatKhr(lineTotal)));

        var remove = document.createElement("button");
        remove.type = "button";
        remove.className = "line-remove";
        remove.setAttribute("aria-label", "Remove " + product.name + " from the sale");
        remove.disabled = state.busy;
        remove.appendChild(createIcon("trash"));
        side.appendChild(remove);
        li.appendChild(side);

        return li;
    }

    function renderCartLineAmounts() {
        if (!isQuoteFresh()) {
            return;
        }
        var quoteLines = new Map();
        state.quote.items.forEach(function (item) { quoteLines.set(item.productId, item); });

        Array.prototype.forEach.call(cartLines.querySelectorAll(".cart-line"), function (lineEl) {
            var productId = Number(lineEl.getAttribute("data-product-id"));
            var quoteItem = quoteLines.get(productId);
            if (!quoteItem) {
                return;
            }
            var totalEl = lineEl.querySelector(".cart-line-total");
            if (totalEl) {
                totalEl.textContent = formatKhr(quoteItem.lineTotalKhr);
            }
            var unitEl = lineEl.querySelector(".cart-line-unit");
            if (unitEl) {
                var taxNote = quoteItem.isTaxable ? "" : " · tax exempt";
                unitEl.textContent = formatKhr(quoteItem.unitPriceKhr) + " each" + taxNote;
            }
        });
    }

    /* ---------------------------------------------------------------------
       Server quotes
       --------------------------------------------------------------------- */
    function isQuoteFresh() {
        return state.cart.size > 0 &&
            !!state.quote &&
            !state.quoteLoading &&
            state.quotedKey === currentKey();
    }

    function updateQuoteLoadingUi() {
        if (state.cart.size > 0 && !isQuoteFresh()) {
            summarySubtotal.textContent = "…";
            summaryDiscount.textContent = "…";
            summaryTax.textContent = "…";
            summaryTotalUsd.textContent = "…";
            summaryTotalKhr.textContent = "…";
            completeTotal.textContent = "";
        }
        updateCompleteButton();
    }

    async function requestQuote() {
        if (state.cart.size === 0) {
            return;
        }

        var seq = ++state.quoteSeq;
        var key = currentKey();
        state.quoteLoading = true;
        updateQuoteLoadingUi();
        renderQrPanelUi();

        try {
            var response = await apiPost("/api/checkout/quote", {
                items: itemsPayload(),
                discountPercent: state.discountPercent,
                branchId: branchIdPayload()
            });

            if (seq !== state.quoteSeq) {
                return;
            }

            if (response.status === 401) {
                redirectToLogin();
                return;
            }

            if (!response.ok) {
                var data = await safeJson(response);
                if (seq !== state.quoteSeq) {
                    return;
                }
                state.quote = null;
                state.quotedKey = null;
                state.quoteLoading = false;
                clearQrPreview();
                renderQuote();
                renderCart();
                showMessage(extractErrors(data, response).join(" "));
                if (response.status === 409 || response.status === 422) {
                    // Prices, stock or availability changed under us: refresh the grid and try once more.
                    loadCatalog();
                }
                return;
            }

            var quote = await response.json();
            if (seq !== state.quoteSeq) {
                return;
            }

            state.quote = quote;
            state.quotedKey = key;
            state.quoteLoading = false;
            hideMessage();
            applyQuoteToCart(quote);
            renderCart();
            renderCartLineAmounts();
            renderQuote();
            renderCatalog();
        } catch (err) {
            if (seq !== state.quoteSeq) {
                return;
            }
            state.quote = null;
            state.quotedKey = null;
            state.quoteLoading = false;
            clearQrPreview();
            renderQuote();
            showMessage("Could not reach the server to price the cart. Check your connection and try again.");
        }
    }

    function applyQuoteToCart(quote) {
        if (!quote || !Array.isArray(quote.items)) {
            return;
        }
        quote.items.forEach(function (item) {
            var line = state.cart.get(item.productId);
            if (line) {
                line.product.stockQuantity = item.stockQuantity;
                line.product.unitPriceKhr = item.unitPriceKhr;
                line.product.unitPriceUsd = item.unitPriceUsd;
            }
            var product = state.catalog.products.find(function (p) { return p.id === item.productId; });
            if (product) {
                product.stockQuantity = item.stockQuantity;
                product.unitPriceKhr = item.unitPriceKhr;
                product.unitPriceUsd = item.unitPriceUsd;
                product.stockStatus = computeStockStatus(item.stockQuantity, product.reorderThreshold);
            }
        });
    }

    function renderQuote() {
        var hasItems = state.cart.size > 0;
        cartSummary.hidden = !hasItems;
        paymentPanel.hidden = !hasItems;
        clearCartBtn.disabled = !hasItems || state.busy;

        var fresh = isQuoteFresh();
        if (fresh) {
            var quote = state.quote;
            summarySubtotal.textContent = formatKhr(quote.subtotalKhr);
            if (summaryDiscount) {
                summaryDiscount.textContent = formatKhr(quote.discountTotalKhr) + " off";
            }
            summaryTax.textContent = formatKhr(quote.taxTotalKhr);
            if (summaryTaxRow) {
                summaryTaxRow.hidden = !(Number(quote.taxTotalKhr) > 0);
            }
            if (summaryTaxRate) {
                summaryTaxRate.textContent = formatPercent(quote.taxRatePercent) + "% on taxable items";
            }
            summaryTotalKhr.textContent = formatKhr(quote.totalKhr);
            summaryTotalUsd.textContent = "≈ " + formatUsd(quote.totalUsd);
            completeTotal.textContent = formatKhr(quote.totalKhr) + " · ≈ " + formatUsd(quote.totalUsd);
        } else if (hasItems) {
            summarySubtotal.textContent = "…";
            summaryDiscount.textContent = "…";
            summaryTax.textContent = "…";
            summaryTotalUsd.textContent = "…";
            summaryTotalKhr.textContent = "…";
            completeTotal.textContent = "";
        } else {
            summarySubtotal.textContent = "—";
            summaryDiscount.textContent = "—";
            summaryTax.textContent = "—";
            summaryTotalUsd.textContent = "—";
            summaryTotalKhr.textContent = "—";
            completeTotal.textContent = "";
        }

        renderQuickTender();
        updateCashChange();
        updateCardState();
        renderQrPanelUi();
        updateCompleteButton();
    }

    /* ---------------------------------------------------------------------
       Discount
       --------------------------------------------------------------------- */
    if (discountInput) {
        var applyDiscount = function () {
            if (!config.canDiscount || state.busy) {
                return;
            }

            var raw = discountInput.value.trim();
            var value = raw === "" ? 0 : Number(raw);
            var message = "";

            if (!Number.isFinite(value)) {
                value = 0;
                message = "Enter a discount percentage between 0 and " + formatPercent(config.maxDiscount) + ".";
            }

            if (value < 0) {
                value = 0;
                message = "Discount cannot be negative.";
            } else if (value > config.maxDiscount) {
                value = config.maxDiscount;
                message = "Discount cannot exceed " + formatPercent(config.maxDiscount) + "%.";
            }

            // Work in whole basis points so "5" and "5.00" are treated as the same discount.
            value = Math.round(value * 100) / 100;
            discountInput.value = value === 0 ? "0" : String(value);
            discountInput.classList.remove("is-invalid");

            if (value === state.discountPercent && !message) {
                return;
            }

            state.discountPercent = value;
            invalidateSaleState();
            if (message) {
                showMessage(message);
            } else {
                hideMessage();
            }
            updateQuoteLoadingUi();
            renderQrPanelUi();
            requestQuote();
        };

        discountInput.addEventListener("change", applyDiscount);
        discountInput.addEventListener("keydown", function (event) {
            if (event.key === "Enter") {
                event.preventDefault();
                discountInput.blur();
            }
        });
    }

    /* ---------------------------------------------------------------------
       Payment method + panels
       --------------------------------------------------------------------- */
    function renderPaymentUi() {
        methodButtons.forEach(function (button) {
            var isActive = button.getAttribute("data-method") === state.method;
            button.classList.toggle("is-active", isActive);
            button.setAttribute("aria-checked", isActive ? "true" : "false");
            button.tabIndex = isActive ? 0 : -1;
        });

        cashPanel.hidden = state.method !== "Cash";
        qrPanel.hidden = state.method !== "Khqr";
        cardPanel.hidden = state.method !== "Card";

        cashCurrencyButtons.forEach(function (button) {
            var isActive = button.getAttribute("data-cash-currency") === state.cashCurrency;
            button.classList.toggle("is-active", isActive);
            button.setAttribute("aria-pressed", isActive ? "true" : "false");
        });
        qrCurrencyButtons.forEach(function (button) {
            var isActive = button.getAttribute("data-qr-currency") === state.qrCurrency;
            button.classList.toggle("is-active", isActive);
            button.setAttribute("aria-pressed", isActive ? "true" : "false");
        });

        updateCashCurrencyUi();
        updateCardState();
        renderQuickTender();
        updateCashChange();
        renderQrPanelUi();
        updateCompleteButton();
    }

    methodButtons.forEach(function (button) {
        button.addEventListener("click", function () {
            if (button.disabled || state.busy) {
                return;
            }
            var method = button.getAttribute("data-method");
            if (method === state.method) {
                return;
            }
            state.method = method;
            invalidateSaleState();
            hideMessage();
            hideCardError();
            renderPaymentUi();
        });
    });

    // Payment method radio group keyboard support (arrow keys move between enabled methods).
    var methodsWrap = document.querySelector(".payment-methods");
    if (methodsWrap) {
        methodsWrap.addEventListener("keydown", function (event) {
            var key = event.key;
            if (key !== "ArrowRight" && key !== "ArrowLeft" && key !== "ArrowDown" && key !== "ArrowUp") {
                return;
            }
            var enabled = methodButtons.filter(function (b) { return !b.disabled; });
            if (enabled.length === 0) {
                return;
            }
            var current = enabled.findIndex(function (b) { return b.getAttribute("data-method") === state.method; });
            if (current < 0) {
                current = 0;
            }
            var step = (key === "ArrowRight" || key === "ArrowDown") ? 1 : -1;
            var next = enabled[(current + step + enabled.length) % enabled.length];
            event.preventDefault();
            next.focus();
            if (next.getAttribute("data-method") !== state.method) {
                next.click();
            }
        });
    }

    /* ---------------------------------------------------------------------
       Cash payment
       --------------------------------------------------------------------- */
    function cashDue() {
        if (!isQuoteFresh()) {
            return null;
        }
        return state.cashCurrency === "Khr" ? state.quote.totalKhr : state.quote.totalUsd;
    }

    function updateCashCurrencyUi() {
        var isKhr = state.cashCurrency === "Khr";
        if (cashTenderPrefix) {
            cashTenderPrefix.textContent = isKhr ? "៛" : "$";
        }
        if (cashTenderSuffix) {
            cashTenderSuffix.textContent = isKhr ? "KHR" : "USD";
        }
        if (cashTenderedLabel) {
            cashTenderedLabel.textContent = isKhr ? "Cash received in KHR (whole riel)" : "Cash received in USD";
        }
        cashTendered.step = isKhr ? "1" : "0.01";
        cashTendered.placeholder = isKhr ? "0" : "0.00";
        cashTendered.inputMode = isKhr ? "numeric" : "decimal";
    }

    function ceilToStep(value, step) {
        return Math.ceil(value / step - 1e-9) * step;
    }

    function renderQuickTender() {
        quickTender.textContent = "";
        var due = cashDue();
        if (due === null) {
            return;
        }

        var options = [];
        if (state.cashCurrency === "Usd") {
            var exact = round2(due);
            options.push({ value: exact, label: formatUsd(exact), exact: true });
            [5, 10, 20, 50, 100].forEach(function (step) {
                var candidate = round2(ceilToStep(exact, step));
                if (candidate > exact + 0.0001 && options.length < 5 && !options.some(function (o) { return Math.abs(o.value - candidate) < 0.0001; })) {
                    options.push({ value: candidate, label: formatUsd(candidate), exact: false });
                }
            });
        } else {
            var dueKhr = Math.round(due);
            options.push({ value: dueKhr, label: formatKhr(dueKhr), exact: true });
            [1000, 5000, 10000, 20000, 50000, 100000, 200000].forEach(function (step) {
                var candidate = ceilToStep(dueKhr, step);
                if (candidate > dueKhr && options.length < 5 && !options.some(function (o) { return o.value === candidate; })) {
                    options.push({ value: candidate, label: formatKhr(candidate), exact: false });
                }
            });
        }

        options.forEach(function (option) {
            var button = document.createElement("button");
            button.type = "button";
            button.className = "quick-btn" + (option.exact ? " is-exact" : "");
            button.textContent = option.label;
            button.title = option.exact ? "Exact amount due" : "Cash received";
            button.setAttribute("data-tender", state.cashCurrency === "Usd" ? option.value.toFixed(2) : String(option.value));
            quickTender.appendChild(button);
        });
    }

    quickTender.addEventListener("click", function (event) {
        var button = event.target.closest(".quick-btn");
        if (!button || state.busy) {
            return;
        }
        cashTendered.value = button.getAttribute("data-tender");
        updateCashChange();
        updateCompleteButton();
        cashTendered.focus();
    });

    function updateCashChange() {
        var due = cashDue();
        var isKhr = state.cashCurrency === "Khr";
        var tender = parseAmount(cashTendered.value);

        changeBox.classList.remove("is-short");
        tenderField.classList.remove("is-short");
        cashShortage.hidden = true;
        cashShortage.textContent = "";
        cashChangeUsdNote.hidden = true;
        cashChangeUsdNote.textContent = "";

        if (due === null) {
            cashChange.textContent = "—";
            return;
        }

        if (tender === null) {
            cashChange.textContent = "—";
            return;
        }

        if (isKhr) {
            if (tender < 0) {
                cashChange.textContent = "—";
                cashShortage.textContent = "Enter a valid cash amount.";
                cashShortage.hidden = false;
                changeBox.classList.add("is-short");
                tenderField.classList.add("is-short");
                return;
            }
            if (!Number.isInteger(tender)) {
                cashChange.textContent = "—";
                cashShortage.textContent = "KHR cash amounts must be in whole riel.";
                cashShortage.hidden = false;
                changeBox.classList.add("is-short");
                tenderField.classList.add("is-short");
                return;
            }
            var dueRiel = Math.round(due);
            var tenderedRiel = Math.round(tender);
            if (tenderedRiel < dueRiel) {
                cashChange.textContent = "—";
                cashShortage.textContent = "Short by " + formatKhr(dueRiel - tenderedRiel);
                cashShortage.hidden = false;
                changeBox.classList.add("is-short");
                tenderField.classList.add("is-short");
                return;
            }
            var changeRiel = tenderedRiel - dueRiel;
            cashChange.textContent = formatKhr(changeRiel);
            if (changeRiel > 0) {
                cashChangeUsdNote.textContent = "≈ " + formatUsd(changeRiel / config.exchangeRate) + " USD at " + formatNumber(config.exchangeRate) + " KHR/USD";
                cashChangeUsdNote.hidden = false;
            }
            return;
        }

        // USD cash: work in cents to avoid floating point surprises.
        var centsDue = Math.round(Number(due) * 100);
        var centsTender = Math.round(tender * 100);
        if (tender < 0) {
            cashChange.textContent = "—";
            cashShortage.textContent = "Enter a valid cash amount.";
            cashShortage.hidden = false;
            changeBox.classList.add("is-short");
            tenderField.classList.add("is-short");
            return;
        }
        if (centsTender < centsDue) {
            cashChange.textContent = "—";
            cashShortage.textContent = "Short by " + formatUsd((centsDue - centsTender) / 100);
            cashShortage.hidden = false;
            changeBox.classList.add("is-short");
            tenderField.classList.add("is-short");
            return;
        }
        var changeUsd = (centsTender - centsDue) / 100;
        cashChange.textContent = formatUsd(changeUsd);
        if (changeUsd > 0) {
            cashChangeUsdNote.textContent = "≈ " + formatKhr(changeUsd * config.exchangeRate) + " at " + formatNumber(config.exchangeRate) + " KHR/USD";
            cashChangeUsdNote.hidden = false;
        }
    }

    cashTendered.addEventListener("input", function () {
        updateCashChange();
        updateCompleteButton();
    });

    cashCurrencyButtons.forEach(function (button) {
        button.addEventListener("click", function () {
            if (state.busy) {
                return;
            }
            var currency = button.getAttribute("data-cash-currency");
            if (currency === state.cashCurrency) {
                return;
            }
            state.cashCurrency = currency;
            cashTendered.value = "";
            invalidateSaleState();
            hideMessage();
            renderPaymentUi();
            cashTendered.focus();
        });
    });

    /* ---------------------------------------------------------------------
       Card payment (placeholder terminal OR a configured gateway)
       --------------------------------------------------------------------- */
    function cardReferenceValue() {
        return cardReference ? cardReference.value.trim() : "";
    }

    function validateCardReference(showError) {
        if (config.cardConfigured || !cardReference) {
            return true;
        }
        var reference = cardReferenceValue();
        if (reference.length === 0) {
            if (showError) {
                showCardError("Enter the approval or reference code from the card terminal.");
            }
            return false;
        }
        if (reference.length < 2 || reference.length > 64) {
            if (showError) {
                showCardError(reference.length < 2
                    ? "The reference code must be at least 2 characters."
                    : "The reference code must be 64 characters or fewer.");
            }
            return false;
        }
        hideCardError();
        return true;
    }

    function updateCardState() {
        if (!cardReference) {
            return;
        }
        cardReference.disabled = state.busy;
    }

    if (cardReference) {
        cardReference.addEventListener("input", function () {
            if (cardReference.value.trim().length >= 2 && cardReference.value.trim().length <= 64) {
                hideCardError();
            }
            updateCompleteButton();
        });
        cardReference.addEventListener("blur", function () {
            if (cardReference.value.trim().length > 0) {
                validateCardReference(true);
            }
            updateCompleteButton();
        });
    }

    /* ---------------------------------------------------------------------
       KHQR preview
       --------------------------------------------------------------------- */
    function clearQrTimer() {
        if (state.qrTimer) {
            window.clearInterval(state.qrTimer);
            state.qrTimer = null;
        }
    }

    function clearQrPreview() {
        clearQrTimer();
        state.qrSeq++;
        state.qrPreview = null;
        state.qrGenerating = false;
        state.qrExpiredNotified = false;
        if (qrImage) {
            qrImage.removeAttribute("src");
            qrImage.alt = "Dynamic KHQR code for this sale";
        }
        if (qrAmount) { qrAmount.textContent = "—"; }
        if (qrBill) { qrBill.textContent = "—"; }
        if (qrExpiry) { qrExpiry.textContent = "—"; }
        if (qrCountdown) {
            qrCountdown.textContent = "";
            qrCountdown.classList.remove("is-expired");
        }
        if (qrPayload) { qrPayload.textContent = ""; }
        if (qrConfirmLabel) { qrConfirmLabel.textContent = "I've received the payment"; }
        hideQrError();
        renderQrPanelUi();
        updateCompleteButton();
    }

    function qrPreviewExpiryMs() {
        if (!state.qrPreview) {
            return 0;
        }
        var expires = Date.parse(state.qrPreview.expiresAtUtc);
        return Number.isFinite(expires) ? expires : 0;
    }

    function isQrPreviewValid() {
        var preview = state.qrPreview;
        if (!preview) {
            return false;
        }
        if (preview.quotedKey !== currentKey()) {
            return false;
        }
        return Date.now() < qrPreviewExpiryMs() - 750;
    }

    function formatExpiryLabel(utcString) {
        var date = new Date(utcString);
        if (Number.isNaN(date.getTime())) {
            return "—";
        }
        return date.toLocaleTimeString("en-US", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
    }

    function formatCountdown(ms) {
        var totalSeconds = Math.max(0, Math.ceil(ms / 1000));
        var minutes = Math.floor(totalSeconds / 60);
        var seconds = totalSeconds % 60;
        return minutes + ":" + String(seconds).padStart(2, "0");
    }

    function updateQrCountdown() {
        var preview = state.qrPreview;
        if (!preview) {
            if (qrCountdown) {
                qrCountdown.textContent = "";
                qrCountdown.classList.remove("is-expired");
            }
            return;
        }

        var remaining = qrPreviewExpiryMs() - Date.now();
        if (remaining > 750) {
            if (qrCountdown) {
                qrCountdown.textContent = formatCountdown(remaining) + " left";
                qrCountdown.classList.remove("is-expired");
            }
            if (!state.busy) {
                qrConfirm.disabled = false;
                qrConfirmLabel.textContent = "I've received the payment";
            }
            return;
        }

        // Expired: keep the code visible inside the open dialog, but block confirmation.
        clearQrTimer();
        if (qrCountdown) {
            qrCountdown.textContent = "Expired";
            qrCountdown.classList.add("is-expired");
        }
        qrConfirm.disabled = true;
        qrConfirmLabel.textContent = "QR code expired";
        if (!state.qrExpiredNotified) {
            state.qrExpiredNotified = true;
            showQrError("This KHQR code has expired. Close this window and generate a new code to charge the customer.");
        }
        renderQrPanelUi();
        updateCompleteButton();
    }

    function startQrTimer() {
        clearQrTimer();
        state.qrTimer = window.setInterval(updateQrCountdown, 500);
    }

    function renderQrPanelUi() {
        if (!khqrGenerate) {
            return;
        }

        var valid = isQrPreviewValid();
        var hasExpiredPreview = !!state.qrPreview && !valid;

        if (!config.khqrEnabled) {
            khqrGenerate.disabled = true;
            khqrGenerateLabel.textContent = "KHQR is disabled";
            khqrPreviewNote.hidden = true;
            return;
        }

        khqrGenerate.disabled = state.busy || state.qrGenerating || !isQuoteFresh();
        if (state.qrGenerating) {
            khqrGenerateLabel.textContent = "Creating KHQR code…";
            khqrPreviewNote.hidden = true;
            return;
        }

        if (valid) {
            khqrGenerateLabel.textContent = "Show KHQR code";
            khqrPreviewNote.textContent = "Bill " + state.qrPreview.billNumber + " · " +
                formatMoney(state.qrPreview.amount, state.qrPreview.currency) +
                " · open the QR code and confirm only after the customer's payment succeeds.";
            khqrPreviewNote.hidden = false;
        } else if (hasExpiredPreview) {
            khqrGenerateLabel.textContent = "Generate new KHQR code";
            khqrPreviewNote.textContent = "The previous KHQR code has expired. Generate a new code to charge the customer.";
            khqrPreviewNote.hidden = false;
        } else {
            khqrGenerateLabel.textContent = "Generate KHQR code";
            khqrPreviewNote.hidden = true;
        }
    }

    function renderQrPreview() {
        var preview = state.qrPreview;
        if (!preview) {
            return;
        }
        qrImage.src = preview.qrImageDataUrl;
        qrImage.alt = "KHQR code to pay " + formatMoney(preview.amount, preview.currency) + " for bill " + preview.billNumber;
        qrAmount.textContent = formatMoney(preview.amount, preview.currency);
        qrBill.textContent = preview.billNumber;
        qrExpiry.textContent = formatExpiryLabel(preview.expiresAtUtc);
        qrPayload.textContent = preview.payload || "";
        qrCountdown.classList.remove("is-expired");
        qrConfirm.disabled = state.busy;
        qrConfirmLabel.textContent = "I've received the payment";
        updateQrCountdown();
    }

    function openQrDialog() {
        if (!state.qrPreview) {
            return;
        }
        renderQrPreview();
        openDialog(qrDialog);
        if (isQrPreviewValid()) {
            startQrTimer();
        }
    }

    qrCurrencyButtons.forEach(function (button) {
        button.addEventListener("click", function () {
            if (state.busy) {
                return;
            }
            var currency = button.getAttribute("data-qr-currency");
            if (currency === state.qrCurrency) {
                return;
            }
            state.qrCurrency = currency;
            qrCurrencyButtons.forEach(function (b) {
                var isActive = b === button;
                b.classList.toggle("is-active", isActive);
                b.setAttribute("aria-pressed", isActive ? "true" : "false");
            });
            // The existing QR was created for the other currency, so it can no longer be used.
            state.qrPreview = null;
            clearQrTimer();
            hideQrError();
            state.qrExpiredNotified = false;
            updateCompleteButton();
            renderQrPanelUi();
        });
    });

    khqrGenerate.addEventListener("click", function () {
        if (state.qrGenerating || state.busy) {
            return;
        }
        if (isQrPreviewValid()) {
            openQrDialog();
            return;
        }
        generateQrPreview();
    });

    async function generateQrPreview() {
        if (!config.khqrEnabled || !isQuoteFresh() || state.busy || state.qrGenerating) {
            return;
        }

        state.qrGenerating = true;
        state.qrExpiredNotified = false;
        hideQrError();
        renderQrPanelUi();
        updateCompleteButton();

        // Tag this request with the exact cart + discount + currency it was created for.
        // Any cart change invalidates the request (clearQrPreview bumps qrSeq), so an old
        // response can never be attached to a newer cart total.
        var seq = ++state.qrSeq;
        var requestKey = currentKey();
        var requestCurrency = state.qrCurrency;

        try {
            var response = await apiPost("/api/checkout/qr-preview", {
                items: itemsPayload(),
                discountPercent: state.discountPercent,
                branchId: branchIdPayload(),
                currency: requestCurrency
            });

            if (seq !== state.qrSeq) {
                return;
            }

            if (response.status === 401) {
                redirectToLogin();
                return;
            }

            if (!response.ok) {
                var data = await safeJson(response);
                var text = extractErrors(data, response).join(" ");
                showQrError(text);
                showMessage(text);
                if (response.status === 409 || response.status === 422) {
                    requestQuote();
                    loadCatalog();
                }
                return;
            }

            if (seq !== state.qrSeq) {
                return;
            }
            var preview = await response.json();
            if (seq !== state.qrSeq) {
                return;
            }
            if (!preview || !preview.qrImageDataUrl) {
                showQrError("The KHQR code could not be created. Please try again.");
                return;
            }
            if (requestKey !== currentKey() || requestCurrency !== state.qrCurrency) {
                return;
            }

            state.qrPreview = {
                billNumber: preview.billNumber,
                payload: preview.payload,
                qrImageDataUrl: preview.qrImageDataUrl,
                currency: preview.currency,
                amount: preview.amount,
                expiresAtUtc: preview.expiresAtUtc,
                quotedKey: requestKey
            };
            state.qrGenerating = false;
            renderQrPanelUi();
            updateCompleteButton();
            openQrDialog();
        } catch (err) {
            if (seq === state.qrSeq) {
                showQrError("Could not reach the server to create the KHQR code. Check your connection and try again.");
            }
        } finally {
            if (seq === state.qrSeq && state.qrGenerating) {
                state.qrGenerating = false;
                renderQrPanelUi();
                updateCompleteButton();
            }
        }
    }

    /* ---------------------------------------------------------------------
       Complete button + payment validation
       --------------------------------------------------------------------- */
    function getPaymentCheck() {
        if (!isQuoteFresh()) {
            return { ok: false, reason: "Waiting for the cart total." };
        }

        var quote = state.quote;

        if (state.method === "Cash") {
            var tender = parseAmount(cashTendered.value);
            if (tender === null) {
                return { ok: false, reason: "Enter the cash amount received." };
            }
            if (tender < 0) {
                return { ok: false, reason: "Enter a valid cash amount." };
            }

            if (state.cashCurrency === "Khr") {
                if (!Number.isInteger(tender)) {
                    return { ok: false, reason: "KHR cash amounts must be in whole riel." };
                }
                if (tender < Math.round(quote.totalKhr)) {
                    return { ok: false, reason: "Cash received is less than the " + formatKhr(quote.totalKhr) + " due." };
                }
                return {
                    ok: true,
                    payment: { method: "Cash", currency: "Khr", tenderedAmount: tender }
                };
            }

            var centsTender = Math.round(tender * 100);
            var centsDue = Math.round(Number(quote.totalUsd) * 100);
            if (centsTender < centsDue) {
                return { ok: false, reason: "Cash received is less than the " + formatUsd(quote.totalUsd) + " due." };
            }
            return {
                ok: true,
                payment: { method: "Cash", currency: "Usd", tenderedAmount: centsTender / 100 }
            };
        }

        if (state.method === "Card") {
            if (config.cardConfigured) {
                return { ok: true, payment: { method: "Card", currency: "Usd" } };
            }
            var reference = cardReferenceValue();
            if (reference.length < 2 || reference.length > 64) {
                return {
                    ok: false,
                    reason: reference.length === 0
                        ? "Enter the approval or reference code from the card terminal."
                        : "The card reference must be between 2 and 64 characters."
                };
            }
            return {
                ok: true,
                payment: { method: "Card", currency: "Usd", cardReference: reference }
            };
        }

        return { ok: true, payment: null };
    }

    function updateCompleteButton() {
        if (!completeBtn) {
            return;
        }

        var fresh = isQuoteFresh();
        var check = { ok: false, reason: "" };
        var can = false;
        var reason = "";

        if (!fresh) {
            reason = state.cart.size === 0 ? "Add a product to the cart first." : "Waiting for the cart total…";
        } else if (state.method === "Cash") {
            check = getPaymentCheck();
            can = check.ok;
            reason = check.reason || "";
        } else if (state.method === "Card") {
            check = getPaymentCheck();
            can = check.ok;
            reason = check.reason || "";
        } else if (state.method === "Khqr") {
            can = config.khqrEnabled && !state.qrGenerating;
            reason = !config.khqrEnabled
                ? "KHQR payments are disabled. Ask an administrator to enable them in Settings."
                : "Creating KHQR code…";
        }

        if (state.busy) {
            can = false;
        }

        completeBtn.disabled = !can;
        completeBtn.title = can ? "" : reason;
    }

    async function handlePrimaryComplete() {
        if (state.busy || !isQuoteFresh()) {
            return;
        }

        if (state.method === "Khqr") {
            if (!config.khqrEnabled) {
                return;
            }
            if (isQrPreviewValid()) {
                openQrDialog();
            } else {
                await generateQrPreview();
            }
            return;
        }

        var check = getPaymentCheck();
        if (!check.ok) {
            if (state.method === "Cash") {
                updateCashChange();
                showMessage(check.reason);
                cashTendered.focus();
            } else if (state.method === "Card") {
                showCardError(check.reason);
                cardReference.focus();
            }
            updateCompleteButton();
            return;
        }

        await completeSale(check.payment, false);
    }

    completeBtn.addEventListener("click", function () {
        handlePrimaryComplete();
    });

    qrConfirm.addEventListener("click", function () {
        if (state.busy || !isQrPreviewValid()) {
            return;
        }
        var preview = state.qrPreview;
        completeSale({
            method: "Khqr",
            currency: preview.currency,
            qrBillNumber: preview.billNumber
        }, true);
    });

    /* ---------------------------------------------------------------------
       Completing the sale
       --------------------------------------------------------------------- */
    function applyBusyUi() {
        if (state.busy) {
            // While a request is in flight, lock the cart controls.
            Array.prototype.forEach.call(cartLines.querySelectorAll("button, input"), function (control) {
                control.disabled = true;
            });
        }
        clearCartBtn.disabled = state.busy || state.cart.size === 0;
        if (cardReference) {
            cardReference.disabled = state.busy;
        }
        updateCompleteButton();
        updateQrConfirmState();
    }

    function updateQrConfirmState() {
        if (!qrConfirm) {
            return;
        }
        if (state.busy) {
            qrConfirm.disabled = true;
            qrConfirmLabel.textContent = "Saving sale…";
            return;
        }
        var valid = !!state.qrPreview && isQrPreviewValid();
        qrConfirm.disabled = !valid;
        qrConfirmLabel.textContent = state.qrPreview && !valid ? "QR code expired" : "I've received the payment";
    }

    async function completeSale(payment, fromQr) {
        if (state.busy || !isQuoteFresh()) {
            return;
        }

        // Created lazily and kept across retries of the same cart so a double-click or flaky network cannot duplicate a sale.
        if (!state.checkoutToken) {
            state.checkoutToken = createUuid();
        }
        var token = state.checkoutToken;

        hideMessage();
        if (fromQr) {
            hideQrError();
        } else if (state.method === "Card") {
            hideCardError();
        }

        state.busy = true;
        completeLabel.textContent = "Saving sale…";
        if (state.qrPreview) {
            qrConfirmLabel.textContent = "Saving sale…";
        }
        applyBusyUi();

        try {
            var response = await apiPost("/api/checkout/complete", {
                checkoutToken: token,
                items: itemsPayload(),
                discountPercent: state.discountPercent,
                branchId: branchIdPayload(),
                payment: payment
            });

            if (response.status === 401) {
                redirectToLogin();
                return;
            }

            if (!response.ok) {
                var data = await safeJson(response);
                var messages = extractErrors(data, response);
                var text = messages.join(" ");

                if (fromQr) {
                    showQrError(text);
                    showMessage(text);
                } else {
                    showMessage(text);
                }

                if (data && data.errors && data.errors["payment.cardReference"] && state.method === "Card") {
                    showCardError(text);
                }

                if (data && data.errors && data.errors.checkoutToken && response.status === 409) {
                    // Token collision (belongs to someone else) — start a fresh attempt next time.
                    state.checkoutToken = null;
                }

                if (response.status === 409 || (data && data.errors && (data.errors.items || data.errors.cart))) {
                    // Stock moved while paying: re-price the cart and refresh the grid; the token is kept for a safe retry.
                    await requestQuote();
                    loadCatalog();
                }
                return;
            }

            var result = await response.json();
            handleCompleted(result);
        } catch (err) {
            var networkMessage = "Could not reach the server. The sale may not be saved yet — check your connection and press complete again. Retrying is safe and will not create a duplicate sale.";
            if (fromQr) {
                showQrError(networkMessage);
            } else {
                showMessage(networkMessage);
            }
        } finally {
            state.busy = false;
            completeLabel.textContent = "Complete sale";
            qrConfirmLabel.textContent = "I've received the payment";
            renderCart();
            applyBusyUi();
            if (state.qrPreview) {
                updateQrCountdown();
            } else {
                updateQrConfirmState();
            }
            renderQrPanelUi();
        }
    }

    function handleCompleted(result) {
        state.busy = false;
        closeDialog(qrDialog);
        populateSuccess(result);
        resetSale(true);
        openDialog(successDialog);
    }

    function populateSuccess(result) {
        var payment = result.payment || {};
        successReceipt.textContent = result.receiptNumber || "—";
        successTotal.textContent = formatKhr(result.totalKhr) + " · ≈ " + formatUsd(result.totalUsd);
        successMethod.textContent = methodLabel(payment.method) + " · " + (payment.currency === "Khr" ? "KHR" : "USD");

        if (payment.method === "Cash") {
            successTenderedLabel.textContent = "Cash received";
            successTendered.textContent = formatMoney(payment.amountTendered, payment.currency);
            successTenderedRow.hidden = false;
            successChangeRow.hidden = false;
            var changeText = formatMoney(payment.changeAmount, payment.currency);
            if (payment.currency === "Khr" && payment.changeAmountUsd > 0) {
                changeText += " (≈ " + formatUsd(payment.changeAmountUsd) + ")";
            } else if (payment.currency === "Usd" && payment.changeAmountKhr > 0) {
                changeText += " (≈ " + formatKhr(payment.changeAmountKhr) + ")";
            }
            successChange.textContent = changeText;
        } else if (payment.method === "Khqr") {
            successTenderedLabel.textContent = "KHQR amount";
            successTendered.textContent = formatMoney(payment.amountTendered, payment.currency);
            successTenderedRow.hidden = false;
            successChangeRow.hidden = true;
        } else {
            successTenderedLabel.textContent = "Card amount";
            successTendered.textContent = formatUsd(payment.amountTendered != null ? payment.amountTendered : result.totalUsd);
            successTenderedRow.hidden = false;
            successChangeRow.hidden = true;
        }

        successReceiptLink.href = "/Sales/Details/" + encodeURIComponent(result.saleId) + "?print=1";
        successReceiptLink.target = "_blank";
        successReceiptLink.rel = "noopener";
    }

    function resetSale(resetPayment) {
        state.busy = false;
        state.quoteSeq++;
        state.cart.clear();
        state.discountPercent = 0;
        saveActiveCartState();
        state.quote = null;
        state.quotedKey = null;
        state.quoteLoading = false;
        state.checkoutToken = null;
        state.qrPreview = null;
        state.qrGenerating = false;
        state.qrExpiredNotified = false;
        clearQrTimer();

        if (discountInput) {
            discountInput.value = "0";
            discountInput.classList.remove("is-invalid");
        }
        cashTendered.value = "";
        if (cardReference) {
            cardReference.value = "";
        }
        hideCardError();
        hideMessage();
        hideQrError();

        if (resetPayment) {
            state.method = "Cash";
            state.cashCurrency = "Khr";
            state.qrCurrency = "Khr";
        }

        renderPaymentUi();
        renderCart();
        renderQuote();
        renderCatalog();
        loadCatalog();
    }

    if (successNew) {
        successNew.addEventListener("click", function () {
            closeDialog(successDialog);
            resetSale(true);
            searchInput.focus();
        });
    }

    if (successDialog) {
        successDialog.addEventListener("close", function () {
            // Cart was already reset when the sale completed; keep the search box ready for the next customer.
            if (!state.busy) {
                searchInput.focus();
            }
        });
    }

    if (branchSelect) {
        branchSelect.addEventListener("change", function () {
            state.branchId = branchSelect.value;
            state.quote = null;
            state.quotedKey = null;
            state.quoteLoading = false;
            invalidateSaleState();
            hideMessage();
            renderQuote();
            loadCatalog();
            if (state.cart.size > 0) {
                requestQuote();
            }
        });
    }

    /* ---------------------------------------------------------------------
       Starting state
       --------------------------------------------------------------------- */
    updateClearButton();
    renderPaymentUi();
    renderCart();
    renderQuote();
    renderCatalog();
    loadCatalog();

    if (window.matchMedia("(min-width: 720px)").matches) {
        searchInput.focus();
    }
})();
