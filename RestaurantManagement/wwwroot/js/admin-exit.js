"use strict";

document.addEventListener("click", async event => {
    if (event.defaultPrevented || event.button !== 0 ||
        event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
        return;
    }

    const link = event.target instanceof Element
        ? event.target.closest("a[href]")
        : null;

    if (!link || link.hasAttribute("download") ||
        (link.target && link.target !== "_self")) {
        return;
    }

    const url = new URL(link.href);

    if (url.origin !== window.location.origin ||
        !["/", "/index.html"].includes(url.pathname)) {
        return;
    }

    event.preventDefault();

    if (link.getAttribute("aria-busy") === "true") {
        return;
    }

    link.setAttribute("aria-busy", "true");

    try {
        const response = await fetch("/api/admin-session/logout", {
            method: "POST",
            credentials: "same-origin",
            headers: {
                "Accept": "application/json",
                "X-Khayyam-Client": "web"
            }
        });

        if (!response.ok) {
            throw new Error(`Admin logout returned HTTP ${response.status}.`);
        }

        window.location.assign(url.href);
    } catch (error) {
        console.error(error);
        window.alert("Could not log out of Admin Panel. Please try Home again.");
    } finally {
        link.removeAttribute("aria-busy");
    }
});

window.addEventListener("pageshow", event => {
    if (event.persisted) {
        window.location.reload();
    }
});