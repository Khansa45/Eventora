(function () {
    "use strict";

    const app = document.getElementById("registrationOverviewApp");
    if (!app) {
        return;
    }

    const eventSelect = document.getElementById("eventSelect");
    const tableBody = document.getElementById("registrationTableBody");
    const countText = document.getElementById("registrationCountText");
    const selectedEventText = document.getElementById("selectedEventText");
    const alertBox = document.getElementById("registrationAlert");
    const pagination = document.getElementById("registrationPagination");
    const paginationList = document.getElementById("registrationPaginationList");
    const rangeText = document.getElementById("registrationRangeText");
    const endpoint = app.dataset.overviewUrl;
    const configuredPageSize = Number.parseInt(app.dataset.pageSize, 10);
    const pageSize = Number.isFinite(configuredPageSize) && configuredPageSize > 0 ? configuredPageSize : 20;

    let currentRequest = null;

    function clearAlert() {
        alertBox.textContent = "";
        alertBox.classList.add("d-none");
    }

    function showAlert(message) {
        alertBox.textContent = message;
        alertBox.classList.remove("d-none");
    }

    function setLoading(isLoading) {
        eventSelect.disabled = isLoading;
    }

    function dateCell(value) {
        const cell = document.createElement("td");
        const date = new Date(value);
        cell.textContent = Number.isNaN(date.getTime())
            ? "—"
            : new Intl.DateTimeFormat(undefined, { dateStyle: "medium", timeStyle: "short" }).format(date);
        return cell;
    }

    function statusCell(value) {
        const cell = document.createElement("td");
        const status = value || "Unknown";
        const normalized = status.toLowerCase();
        const badgeClass = normalized === "confirmed"
            ? "badge-confirmed"
            : normalized === "cancelled" || normalized === "canceled"
                ? "badge-cancelled"
                : "badge-other";
        const badge = document.createElement("span");
        badge.className = badgeClass;
        badge.textContent = status;
        cell.appendChild(badge);
        return cell;
    }

    function renderEmpty(title, detail) {
        tableBody.replaceChildren();
        const row = document.createElement("tr");
        const cell = document.createElement("td");
        cell.colSpan = 3;
        const state = document.createElement("div");
        state.className = "empty-state";
        const icon = document.createElement("i");
        icon.className = "bi bi-ticket-perforated";
        const heading = document.createElement("div");
        heading.className = "fw-semibold";
        heading.textContent = title;
        const description = document.createElement("div");
        description.className = "small";
        description.textContent = detail;
        state.append(icon, heading, description);
        cell.appendChild(state);
        row.appendChild(cell);
        tableBody.appendChild(row);
    }

    function renderRegistrations(items) {
        tableBody.replaceChildren();
        items.forEach(function (item) {
            const row = document.createElement("tr");
            const nameCell = document.createElement("td");
            nameCell.className = "student-name";
            nameCell.textContent = item.studentName || "—";
            row.append(nameCell, dateCell(item.registeredAt), statusCell(item.status));
            tableBody.appendChild(row);
        });
    }

    function addPageButton(label, page, isCurrent, isDisabled) {
        const item = document.createElement("li");
        item.className = "page-item" + (isCurrent ? " active" : "") + (isDisabled ? " disabled" : "");
        const button = document.createElement("button");
        button.type = "button";
        button.className = "page-link";
        button.textContent = label;
        if (isCurrent) {
            button.setAttribute("aria-current", "page");
        }
        if (!isDisabled) {
            button.dataset.page = String(page);
        }
        item.appendChild(button);
        paginationList.appendChild(item);
    }

    function renderPagination(page, totalPages) {
        paginationList.replaceChildren();
        pagination.classList.toggle("d-none", totalPages <= 1);
        if (totalPages <= 1) {
            return;
        }

        addPageButton("Prev", page - 1, false, page <= 1);
        const start = Math.max(1, Math.min(page - 2, totalPages - 4));
        const end = Math.min(totalPages, start + 4);
        for (let number = start; number <= end; number += 1) {
            addPageButton(String(number), number, number === page, false);
        }
        addPageButton("Next", page + 1, false, page >= totalPages);
    }

    async function loadRegistrations(page) {
        const eventId = Number.parseInt(eventSelect.value, 10);
        if (!Number.isFinite(eventId) || eventId <= 0) {
            countText.textContent = "0 registrations";
            selectedEventText.textContent = "Select an event to view its registrations.";
            rangeText.textContent = "";
            pagination.classList.add("d-none");
            renderEmpty("Choose an event", "Select an event above to view its registrations.");
            return;
        }

        if (currentRequest) {
            currentRequest.abort();
        }
        currentRequest = new AbortController();
        const requestController = currentRequest;
        clearAlert();
        setLoading(true);

        const parameters = new URLSearchParams({
            eventId: String(eventId),
            page: String(page),
            pageSize: String(pageSize)
        });

        try {
            const response = await fetch(endpoint + "?" + parameters.toString(), {
                method: "GET",
                credentials: "same-origin",
                cache: "no-store",
                headers: { "Accept": "application/json" },
                signal: requestController.signal
            });

            if (requestController !== currentRequest) {
                return;
            }

            if (!response.ok) {
                let message = "Registrations could not be loaded. Please try again.";
                try {
                    const error = await response.json();
                    if (error && error.message) {
                        message = error.message;
                    }
                } catch (parseError) {
                    showAlert(message);
                    return;
                }
                showAlert(message);
                return;
            }

            const data = await response.json();
            if (requestController !== currentRequest) {
                return;
            }

            const selectedOption = eventSelect.options[eventSelect.selectedIndex];
            const eventTitle = selectedOption ? selectedOption.textContent : "this event";
            const totalCount = Number(data.totalCount) || 0;
            const currentPage = Number(data.page) || 1;
            const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
            const items = Array.isArray(data.registrations) ? data.registrations : [];
            const from = totalCount === 0 ? 0 : ((currentPage - 1) * pageSize) + 1;
            const to = Math.min(currentPage * pageSize, totalCount);

            countText.textContent = totalCount === 1 ? "1 registration" : totalCount + " registrations";
            selectedEventText.textContent = "Registrations for " + eventTitle + ".";
            rangeText.textContent = totalCount === 0
                ? "No registrations"
                : "Showing " + from + "-" + to + " of " + totalCount;

            if (items.length === 0) {
                renderEmpty("No registrations yet", "No students have registered for this event.");
            } else {
                renderRegistrations(items);
            }
            renderPagination(currentPage, totalPages);
        } catch (error) {
            if (requestController === currentRequest && error.name !== "AbortError") {
                showAlert("Registrations could not be loaded. Please try again.");
            }
        } finally {
            if (requestController === currentRequest) {
                setLoading(false);
            }
        }
    }

    eventSelect.addEventListener("change", function () {
        loadRegistrations(1);
    });

    paginationList.addEventListener("click", function (event) {
        const button = event.target.closest("button[data-page]");
        if (!button || button.disabled) {
            return;
        }
        const page = Number.parseInt(button.dataset.page, 10);
        if (Number.isFinite(page) && page > 0) {
            loadRegistrations(page);
        }
    });

    const hasEvents = Array.from(eventSelect.options).some(function (option) {
        return Number.parseInt(option.value, 10) > 0;
    });

    if (hasEvents) {
        loadRegistrations(1);
    } else {
        setLoading(true);
        eventSelect.disabled = true;
    }
}());
