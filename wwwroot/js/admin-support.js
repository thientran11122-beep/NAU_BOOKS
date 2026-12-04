(() => {
    const workspace = document.getElementById("adminSupport");
    if (!workspace) return;

    const list = document.getElementById("supportConversationList");
    const count = document.getElementById("supportConversationCount");
    const emptyChat = document.getElementById("supportChatEmpty");
    const activeChat = document.getElementById("supportChatActive");
    const customerAvatar = document.getElementById("supportCustomerAvatar");
    const customerName = document.getElementById("supportCustomerName");
    const customerEmail = document.getElementById("supportCustomerEmail");
    const customerPhone = document.getElementById("supportCustomerPhone");
    const statusButton = document.getElementById("supportStatusButton");
    const connectionStatus = document.getElementById("supportConnectionStatus");
    const messageList = document.getElementById("supportMessageList");
    const messageForm = document.getElementById("supportMessageForm");
    const messageInput = document.getElementById("supportMessageInput");
    const sendButton = document.getElementById("supportSendButton");

    let connection = null;
    let connectionPromise = null;
    let supportJoined = false;
    let selectedConversationId = null;
    let selectedStatus = "Open";
    let messagesById = new Map();

    function setConnectionStatus(message, isError = false) {
        connectionStatus.textContent = message;
        connectionStatus.classList.toggle("is-error", isError);
    }

    function formatDate(value) {
        const date = new Date(value);
        if (Number.isNaN(date.getTime())) return "";

        return date.toLocaleString("vi-VN", {
            day: "2-digit",
            month: "2-digit",
            hour: "2-digit",
            minute: "2-digit"
        });
    }

    function createConversationItem() {
        const item = document.createElement("button");
        item.type = "button";
        item.className = "support-conversation";

        const avatar = document.createElement("span");
        avatar.className = "support-conversation-avatar";

        const copy = document.createElement("span");
        copy.className = "support-conversation-copy";

        const topLine = document.createElement("span");
        topLine.className = "support-conversation-topline";

        const name = document.createElement("strong");
        const time = document.createElement("time");
        topLine.append(name, time);

        const preview = document.createElement("span");
        preview.className = "support-conversation-preview";

        const lastMessage = document.createElement("span");
        preview.appendChild(lastMessage);
        copy.append(topLine, preview);
        item.append(avatar, copy);

        return item;
    }

    function updateConversationItem(summary) {
        if (!summary?.id) return;

        let item = Array.from(
            list.querySelectorAll(".support-conversation")
        ).find(element =>
            element.dataset.conversationId === summary.id
        );

        if (!item) {
            list.querySelector(".support-list-empty")?.remove();
            item = createConversationItem();
            list.prepend(item);
        }

        const unread = Number(summary.unreadByAdmin) || 0;
        const customer = summary.customerName || "Khách hàng";
        const previewText = summary.lastMessage || "Chưa có tin nhắn";

        item.dataset.conversationId = summary.id;
        item.dataset.customerName = customer;
        item.dataset.email = summary.email || "";
        item.dataset.phone = summary.phone || "";
        item.dataset.lastMessage = previewText;
        item.dataset.lastMessageAt = summary.lastMessageAt || "";
        item.dataset.status = summary.status || "Open";
        item.dataset.unreadByAdmin = String(unread);
        item.classList.toggle(
            "active",
            item.dataset.conversationId === selectedConversationId
        );

        const avatar = item.querySelector(".support-conversation-avatar");
        const name = item.querySelector(".support-conversation-topline strong");
        const time = item.querySelector(".support-conversation-topline time");
        const preview = item.querySelector(".support-conversation-preview");
        const lastMessage = preview.querySelector("span:first-child");

        avatar.textContent = customer.trim().charAt(0).toUpperCase() || "?";
        name.textContent = customer;
        time.textContent = formatDate(summary.lastMessageAt);
        lastMessage.textContent = previewText;
        preview.querySelector(".support-unread-badge")?.remove();

        if (unread > 0) {
            const badge = document.createElement("span");
            badge.className = "support-unread-badge";
            badge.textContent = String(unread);
            preview.appendChild(badge);
        }

        list.prepend(item);
        count.textContent = String(
            list.querySelectorAll(".support-conversation").length
        );

        if (selectedConversationId === summary.id) {
            customerName.textContent = customer;
            customerEmail.textContent = summary.email || "Email chưa cung cấp";
            customerPhone.textContent = summary.phone || "Số điện thoại chưa cung cấp";
            customerAvatar.textContent =
                customer.trim().charAt(0).toUpperCase() || "?";
            updateStatusButton(summary.status || selectedStatus);
        }
    }

    function updateStatusButton(status) {
        selectedStatus = status === "Closed" ? "Closed" : "Open";
        statusButton.textContent = selectedStatus === "Open"
            ? "Đang mở · Đóng hội thoại"
            : "Đã đóng · Mở lại";
        statusButton.classList.toggle(
            "is-open",
            selectedStatus === "Open"
        );
        statusButton.classList.toggle(
            "is-closed",
            selectedStatus === "Closed"
        );
        statusButton.disabled = !connection ||
            connection.state !== window.signalR.HubConnectionState.Connected;
    }

    function renderMessages() {
        const messages = Array.from(messagesById.values())
            .sort((left, right) =>
                new Date(left.sentAt) - new Date(right.sentAt)
            );

        messageList.replaceChildren();

        for (const message of messages) {
            const wrapper = document.createElement("article");
            wrapper.className = "support-message " +
                (message.senderType === "Admin" ? "admin" : "customer");

            const meta = document.createElement("div");
            meta.className = "support-message-meta";

            const sender = document.createElement("span");
            sender.textContent = message.senderName || "Khách hàng";

            const time = document.createElement("time");
            time.textContent = formatDate(message.sentAt);
            meta.append(sender, time);

            const content = document.createElement("div");
            content.className = "support-message-content";
            content.textContent = message.content || "";
            wrapper.append(meta, content);
            messageList.appendChild(wrapper);
        }

        messageList.scrollTop = messageList.scrollHeight;
    }

    function receiveMessage(message) {
        if (message.conversationId !== selectedConversationId) return;

        const key = message.id ||
            `${message.sentAt}:${message.senderId}:${message.content}`;
        messagesById.set(key, message);
        renderMessages();
    }

    function ensureConnection() {
        if (!window.signalR) {
            return Promise.reject(
                new Error("SignalR client chưa được tải.")
            );
        }

        if (!connection) {
            connection = new window.signalR.HubConnectionBuilder()
                .withUrl("/chatHub")
                .withAutomaticReconnect()
                .build();

            connection.on("ReceiveMessage", receiveMessage);
            connection.on("ConversationUpdated", updateConversationItem);
            connection.on("ConversationStatusUpdated", status => {
                if (selectedConversationId) updateStatusButton(status);
            });

            connection.onreconnecting(() => {
                setConnectionStatus("Đang kết nối lại...");
                sendButton.disabled = true;
                statusButton.disabled = true;
            });

            connection.onreconnected(async () => {
                try {
                    await connection.invoke("JoinAdminSupport");
                    supportJoined = true;

                    if (selectedConversationId) {
                        await connection.invoke(
                            "JoinAdminConversation",
                            selectedConversationId
                        );
                    }

                    setConnectionStatus("");
                    sendButton.disabled = false;
                    updateStatusButton(selectedStatus);
                } catch (error) {
                    setConnectionStatus(
                        error.message || "Không thể kết nối lại Live Chat.",
                        true
                    );
                }
            });

            connection.onclose(() => {
                supportJoined = false;
                sendButton.disabled = true;
                statusButton.disabled = true;
                setConnectionStatus("Mất kết nối Live Chat.", true);
            });
        }

        if (connection.state === window.signalR.HubConnectionState.Connected) {
            return joinAdminSupport();
        }

        if (!connectionPromise) {
            connectionPromise = connection.start()
                .finally(() => {
                    connectionPromise = null;
                });
        }

        return connectionPromise.then(joinAdminSupport);
    }

    async function joinAdminSupport() {
        if (supportJoined) return;

        await connection.invoke("JoinAdminSupport");
        supportJoined = true;
    }

    async function selectConversation(item) {
        const id = item.dataset.conversationId;
        if (!id) return;

        selectedConversationId = id;
        messagesById = new Map();
        messageList.replaceChildren();

        list.querySelectorAll(".support-conversation").forEach(element => {
            element.classList.toggle(
                "active",
                element.dataset.conversationId === id
            );
        });

        emptyChat.hidden = true;
        activeChat.hidden = false;
        customerName.textContent = item.dataset.customerName || "Khách hàng";
        customerEmail.textContent =
            item.dataset.email || "Email chưa cung cấp";
        customerPhone.textContent =
            item.dataset.phone || "Số điện thoại chưa cung cấp";
        customerAvatar.textContent =
            (item.dataset.customerName || "?").trim().charAt(0).toUpperCase();
        updateStatusButton(item.dataset.status || "Open");
        setConnectionStatus("Đang tải hội thoại...");

        try {
            await ensureConnection();
            await connection.invoke("JoinAdminConversation", id);

            const url = new URL(
                workspace.dataset.messagesUrl,
                window.location.origin
            );
            url.searchParams.set("id", id);

            const response = await fetch(url, {
                cache: "no-store",
                credentials: "same-origin"
            });

            if (!response.ok)
                throw new Error("Không tải được lịch sử hội thoại.");

            const data = await response.json();
            if (selectedConversationId !== id) return;

            customerName.textContent =
                data.conversation.customerName || "Khách hàng";
            customerEmail.textContent =
                data.conversation.email || "Email chưa cung cấp";
            customerPhone.textContent =
                data.conversation.phone || "Số điện thoại chưa cung cấp";
            customerAvatar.textContent =
                (data.conversation.customerName || "?")
                    .trim()
                    .charAt(0)
                    .toUpperCase();
            updateStatusButton(data.conversation.status);

            for (const message of data.messages) {
                const key = message.id ||
                    `${message.sentAt}:${message.senderId}:${message.content}`;
                messagesById.set(key, message);
            }

            renderMessages();
            setConnectionStatus("");
            messageInput.disabled = false;
            sendButton.disabled = false;
            messageInput.focus();
        } catch (error) {
            setConnectionStatus(
                error.message || "Không thể tải hội thoại.",
                true
            );
        }
    }

    async function sendMessage(event) {
        event.preventDefault();

        const content = messageInput.value.trim();
        if (!content || !selectedConversationId || !connection) return;

        sendButton.disabled = true;

        try {
            await connection.invoke(
                "SendAdminMessage",
                selectedConversationId,
                content
            );
            messageInput.value = "";
            setConnectionStatus("");
        } catch (error) {
            setConnectionStatus(
                error.message || "Không gửi được tin nhắn.",
                true
            );
        } finally {
            sendButton.disabled =
                connection.state !== window.signalR.HubConnectionState.Connected;
            messageInput.focus();
        }
    }

    async function updateStatus() {
        if (!selectedConversationId || !connection) return;

        const nextStatus = selectedStatus === "Open" ? "Closed" : "Open";
        statusButton.disabled = true;

        try {
            await connection.invoke(
                "UpdateConversationStatus",
                selectedConversationId,
                nextStatus
            );
            setConnectionStatus("");
        } catch (error) {
            setConnectionStatus(
                error.message || "Không cập nhật được trạng thái hội thoại.",
                true
            );
        } finally {
            updateStatusButton(selectedStatus);
        }
    }

    list.addEventListener("click", event => {
        const item = event.target.closest(".support-conversation");
        if (item) selectConversation(item);
    });

    messageForm.addEventListener("submit", sendMessage);
    statusButton.addEventListener("click", updateStatus);

    ensureConnection()
        .then(() => setConnectionStatus(""))
        .catch(error => {
            setConnectionStatus(
                error.message || "Không kết nối được Live Chat.",
                true
            );
        });
})();
