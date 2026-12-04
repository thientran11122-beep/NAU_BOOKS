
(() => {
    const widget = document.getElementById("nauChatWidget");
    if (!widget) return;

    const panel = document.getElementById("nauChatPanel");
    const toggle = document.getElementById("nauChatToggle");
    const minimize = document.getElementById("nauChatMinimize");
    const close = document.getElementById("nauChatClose");
    const startForm = document.getElementById("nauChatStart");
    const messageForm = document.getElementById("nauChatForm");
    const messages = document.getElementById("nauChatMessages");
    const input = document.getElementById("nauChatInput");
    const text = widget.dataset;

    let connection = null;
    let conversationId = null;
    let connected = false;
    let starting = false;

    function openChat() {
        panel.classList.add("open");
        toggle.setAttribute("aria-expanded", "true");
    }

    function minimizeChat() {
        panel.classList.remove("open");
        toggle.setAttribute("aria-expanded", "false");
    }

    function closeChat() {
        minimizeChat();
        conversationId = null;
        connected = false;
        startForm.classList.remove("nau-chat-hidden");
        messageForm.classList.add("nau-chat-hidden");
        input.value = "";
        messages.querySelectorAll(".nau-chat-message")
            .forEach(element => element.remove());

        if (connection) {
            const previousConnection = connection;
            connection = null;
            previousConnection.stop().catch(error => {
                console.warn("Could not stop the chat connection.", error);
            });
        }
    }

    function addMessage(message) {
        const div = document.createElement("div");

        div.className = "nau-chat-message " +
            (message.senderType === "Customer" ? "customer" : "admin");

        div.textContent = message.content;

        messages.appendChild(div);
        messages.scrollTop = messages.scrollHeight;
    }

    async function loadHistory() {
        const response = await fetch(
            `/api/chat/${encodeURIComponent(conversationId)}/messages`,
            { cache: "no-store" }
        );

        if (!response.ok) {
            throw new Error(text.historyError);
        }

        const history = await response.json();

        messages.querySelectorAll(".nau-chat-message")
            .forEach(element => element.remove());

        history.forEach(addMessage);
    }

    async function connectHub() {
        if (!window.signalR) {
            throw new Error(text.signalrError);
        }

        if (!connection) {
            connection = new signalR.HubConnectionBuilder()
                .withUrl("/chatHub")
                .withAutomaticReconnect()
                .build();

            connection.on("ReceiveMessage", addMessage);

            connection.onreconnected(async () => {
                try {
                    await connection.invoke(
                        "JoinVisitorConversation",
                        conversationId
                    );
                    connected = true;
                } catch (error) {
                    connected = false;
                    console.error("Could not rejoin the chat conversation.", error);
                }
            });

            connection.onclose(() => {
                connected = false;
            });
        }

        if (connection.state === signalR.HubConnectionState.Disconnected) {
            await connection.start();
        }

        await connection.invoke(
            "JoinVisitorConversation",
            conversationId
        );

        connected = true;
    }

    async function startChat(event) {
        event.preventDefault();

        if (starting) return;

        starting = true;

        const button = startForm.querySelector("button");
        button.disabled = true;

        try {
            const payload = {
                name: document.getElementById("nauChatName").value.trim(),
                email: document.getElementById("nauChatEmail").value.trim(),
                phone: document.getElementById("nauChatPhone").value.trim()
            };

            if (!payload.name) {
                alert(text.requiredName);
                return;
            }

            const response = await fetch("/api/chat/create", {
                method: "POST",
                headers: {
                    "Content-Type": "application/json"
                },
                body: JSON.stringify(payload)
            });

            if (!response.ok) {
                throw new Error(text.startError);
            }

            const data = await response.json();
            conversationId = data.conversationId;

            await connectHub();
            await loadHistory();

            startForm.classList.add("nau-chat-hidden");
            messageForm.classList.remove("nau-chat-hidden");
            input.focus();

        } catch (error) {
            alert(error.message || text.connectionError);
        } finally {
            starting = false;
            button.disabled = false;
        }
    }

    async function sendMessage(event) {
        event.preventDefault();

        const content = input.value.trim();

        if (!content || !conversationId || !connected) return;

        const button = messageForm.querySelector("button");
        button.disabled = true;

        try {
            await connection.invoke(
                "SendVisitorMessage",
                conversationId,
                content
            );

            input.value = "";
        } catch {
            alert(text.sendError);
        } finally {
            button.disabled = false;
            input.focus();
        }
    }

    toggle.addEventListener("click", () => {
        if (panel.classList.contains("open")) minimizeChat();
        else openChat();
    });

    minimize.addEventListener("click", minimizeChat);
    close.addEventListener("click", closeChat);
    startForm.addEventListener("submit", startChat);
    messageForm.addEventListener("submit", sendMessage);
})();
