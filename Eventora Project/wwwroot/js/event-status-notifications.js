(function () {
    "use strict";

    var container = document.getElementById("eventStatusNotificationContainer");
    if (!container || typeof signalR === "undefined" || typeof bootstrap === "undefined") {
        return;
    }

    var seenNotificationIds = new Set();

    var connection = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/notifications")
        .withAutomaticReconnect([0, 2000, 5000, 10000])
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    function showNotificationToast(notification) {
        var notificationId = notification && notification.notificationId
            ? String(notification.notificationId)
            : "";

        if (notificationId && seenNotificationIds.has(notificationId)) {
            return;
        }

        if (notificationId) {
            seenNotificationIds.add(notificationId);
        }

        var isApproved = notification && notification.status === "Approved";
        var message = notification && notification.message
            ? String(notification.message)
            : "Your event status has changed.";

        var toastElement = document.createElement("div");
        toastElement.className = "toast align-items-center border-0 " +
            (isApproved ? "text-bg-success" : "text-bg-danger");
        toastElement.setAttribute("role", "alert");
        toastElement.setAttribute("aria-live", "assertive");
        toastElement.setAttribute("aria-atomic", "true");
        toastElement.innerHTML =
            '<div class="d-flex">' +
                '<div class="toast-body">' +
                    '<div class="fw-semibold mb-1">' +
                        '<i class="bi ' + (isApproved ? "bi-check-circle-fill" : "bi-x-circle-fill") + ' me-1"></i>' +
                        '<span class="js-toast-heading"></span>' +
                    '</div>' +
                    '<div class="js-toast-message"></div>' +
                '</div>' +
                '<button type="button" class="btn-close btn-close-white me-2 m-auto" data-bs-dismiss="toast" aria-label="Close"></button>' +
            '</div>';

        toastElement.querySelector(".js-toast-heading").textContent =
            isApproved ? "Event approved" : "Event rejected";
        toastElement.querySelector(".js-toast-message").textContent = message;

        container.appendChild(toastElement);
        toastElement.addEventListener("hidden.bs.toast", function () {
            toastElement.remove();
        });

        bootstrap.Toast.getOrCreateInstance(toastElement, {
            autohide: true,
            delay: 6000
        }).show();
    }

    connection.on("ReceiveEventStatusNotification", showNotificationToast);

    function startConnection() {
        connection.start().catch(function (error) {
            console.error("Event status notification connection failed.", error);
            window.setTimeout(startConnection, 5000);
        });
    }

    startConnection();
})();
