let configCollapsed = false;

function toggleConfig() {
    configCollapsed = !configCollapsed;
    const configPanel = document.getElementById('configPanel');
    const chatPanel = document.getElementById('chatPanel');

    if (configCollapsed) {
        configPanel.classList.add('collapsed');
        chatPanel.classList.remove('col-md-8');
        chatPanel.classList.add('col-md-12');
    } else {
        configPanel.classList.remove('collapsed');
        chatPanel.classList.remove('col-md-12');
        chatPanel.classList.add('col-md-8');
    }
}

function getCookie(name) {
    const value = `; ${document.cookie}`;
    const parts = value.split(`; ${name}=`);
    if (parts.length === 2) return parts.pop().split(';').shift();
    return null;
}

function setCookie(name, value, days = 365) {
    const expires = new Date(Date.now() + days * 864e5).toUTCString();
    document.cookie = `${name}=${encodeURIComponent(value)}; expires=${expires}; path=/`;
}

function saveConfig() {
    const model = document.getElementById('modelSelect').value;
    const apiKey = document.getElementById('apiKey').value;
    const systemPrompt = document.getElementById('systemPrompt').value;
    const azureEndpoint = document.getElementById('azureEndpoint').value;
    const ollamaEndpoint = document.getElementById('ollamaEndpoint').value;

    const config = {
        model,
        apiKey,
        systemPrompt,
        azureEndpoint,
        ollamaEndpoint,
        mcpServers: getMcpServers()
    };

    setCookie('aiChatConfig', JSON.stringify(config));
    updateProviderFields();
}

function loadConfig() {
    const configStr = getCookie('aiChatConfig');
    if (configStr) {
        try {
            const config = JSON.parse(decodeURIComponent(configStr));
            document.getElementById('modelSelect').value = config.model || 'gpt-4o-mini|openai';
            document.getElementById('apiKey').value = config.apiKey || '';
            document.getElementById('systemPrompt').value = config.systemPrompt || '';
            document.getElementById('azureEndpoint').value = config.azureEndpoint || '';
            document.getElementById('ollamaEndpoint').value = config.ollamaEndpoint || 'http://localhost:11434';

            if (config.mcpServers && Array.isArray(config.mcpServers)) {
                config.mcpServers.forEach(url => addMcpServerToList(url));
            }
        } catch (e) {
            console.error('Error loading config:', e);
        }
    }
    updateProviderFields();
}

function updateProviderFields() {
    const model = document.getElementById('modelSelect').value;
    const provider = model.split('|')[1];

    document.getElementById('azureEndpointDiv').style.display = provider === 'azureopenai' ? 'block' : 'none';
    document.getElementById('ollamaEndpointDiv').style.display = provider === 'ollama' ? 'block' : 'none';
}

function getMcpServers() {
    const servers = [];
    document.querySelectorAll('.mcp-server-item').forEach(item => {
        servers.push(item.dataset.url);
    });
    return servers;
}

function addMcpServerToList(url) {
    const container = document.getElementById('mcpServersList');
    const exists = Array.from(container.querySelectorAll('.mcp-server-item')).some(
        item => item.dataset.url === url
    );

    if (exists) return;

    const div = document.createElement('div');
    div.className = 'mcp-server-item';
    div.dataset.url = url;
    div.innerHTML = `
        <div class="d-flex justify-content-between align-items-center">
            <span class="text-truncate flex-grow-1"><i class="bi bi-hdd-network"></i> ${url}</span>
            <button class="btn btn-sm btn-danger" onclick="removeMcpServer(this)">
                <i class="bi bi-x"></i>
            </button>
        </div>
    `;
    container.appendChild(div);
}

function addMcpServer() {
    const url = document.getElementById('newMcpUrl').value.trim();
    if (url) {
        addMcpServerToList(url);
        document.getElementById('newMcpUrl').value = '';
        saveConfig();
    }
}

function addMcpFromExample(url) {
    addMcpServerToList(url);
    saveConfig();
}

function removeMcpServer(btn) {
    btn.closest('.mcp-server-item').remove();
    saveConfig();
    // Clear tools list when servers change
    document.getElementById('mcpToolsSection').style.display = 'none';
    document.getElementById('mcpToolsList').innerHTML = '';
}

async function loadMcpTools() {
    const servers = getMcpServers();

    if (servers.length === 0) {
        alert('Nessun server MCP configurato');
        return;
    }

    const toolsList = document.getElementById('mcpToolsList');
    const toolsSection = document.getElementById('mcpToolsSection');

    toolsList.innerHTML = '<div class="text-center"><div class="spinner-border spinner-border-sm" role="status"></div> Caricamento tools...</div>';
    toolsSection.style.display = 'block';

    try {
        const response = await fetch(`/Index?handler=McpTools&servers=${encodeURIComponent(JSON.stringify(servers))}`);
        const tools = await response.json();

        if (tools.error) {
            toolsList.innerHTML = `<div class="alert alert-danger">Errore: ${tools.error}</div>`;
            return;
        }

        if (tools.length === 0) {
            toolsList.innerHTML = '<div class="text-muted">Nessun tool disponibile</div>';
            return;
        }

        toolsList.innerHTML = '';
        tools.forEach(tool => {
            const toolDiv = document.createElement('div');
            toolDiv.className = 'mcp-tool-item';
            toolDiv.innerHTML = `
                <strong>${tool.name}</strong>
                <small><i class="bi bi-server"></i> ${tool.server}</small>
                <small>${tool.description}</small>
            `;
            toolsList.appendChild(toolDiv);
        });

    } catch (error) {
        toolsList.innerHTML = `<div class="alert alert-danger">Errore di connessione: ${error.message}</div>`;
    }
}

function addMessage(role, content) {
    const messagesDiv = document.getElementById('chatMessages');
    const messageDiv = document.createElement('div');
    messageDiv.className = `message ${role}`;
    messageDiv.textContent = content;
    messagesDiv.appendChild(messageDiv);
    messagesDiv.scrollTop = messagesDiv.scrollHeight;
}

function showTyping() {
    document.getElementById('typingIndicator').style.display = 'block';
}

function hideTyping() {
    document.getElementById('typingIndicator').style.display = 'none';
}

function clearChat() {
    if (confirm('Vuoi davvero cancellare tutta la conversazione?')) {
        document.getElementById('chatMessages').innerHTML = '';
        $.post('/Index?handler=ClearHistory');
        addMessage('system', 'Conversazione resettata');
    }
}

async function saveHistory(userMessage, assistantMessage) {
    try {
        const response = await fetch('/Index?handler=SaveHistory', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': document.getElementById('RequestVerificationToken').value
            },
            body: JSON.stringify({
                userMessage: userMessage,
                assistantMessage: assistantMessage
            })
        });

        const result = await response.json();
        if (!result.success) {
            console.error('Errore nel salvataggio della cronologia:', result.error);
        }
    } catch (error) {
        console.error('Errore nel salvataggio della cronologia:', error);
    }
}

// Initialize on document ready
$(document).ready(function () {
    loadConfig();

    // Chat form submission
    $('#chatForm').on('submit', async function (e) {
        e.preventDefault();

        const input = document.getElementById('messageInput');
        const message = input.value.trim();

        if (!message) return;

        const sendBtn = document.getElementById('sendBtn');
        sendBtn.disabled = true;
        input.disabled = true;

        addMessage('user', message);
        input.value = '';

        showTyping();

        const config = {
            model: document.getElementById('modelSelect').value,
            apiKey: document.getElementById('apiKey').value,
            systemPrompt: document.getElementById('systemPrompt').value,
            azureEndpoint: document.getElementById('azureEndpoint').value,
            ollamaEndpoint: document.getElementById('ollamaEndpoint').value,
            mcpServers: getMcpServers()
        };

        try {
            const response = await fetch('/Index?handler=Chat', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': document.getElementById('RequestVerificationToken').value
                },
                body: JSON.stringify({
                    message: message,
                    config: config
                })
            });

            hideTyping();

            if (!response.ok) {
                throw new Error('Network response was not ok');
            }

            const reader = response.body.getReader();
            const decoder = new TextDecoder();
            let assistantMessage = '';
            let messageDiv = null;

            while (true) {
                const { done, value } = await reader.read();
                if (done) break;

                const chunk = decoder.decode(value, { stream: true });
                assistantMessage += chunk;

                if (!messageDiv) {
                    const messagesDiv = document.getElementById('chatMessages');
                    messageDiv = document.createElement('div');
                    messageDiv.className = 'message assistant';
                    messagesDiv.appendChild(messageDiv);
                }

                messageDiv.textContent = assistantMessage;
                messageDiv.scrollIntoView({ behavior: 'smooth', block: 'end' });
            }

            // Salva la cronologia dopo il completamento dello streaming
            await saveHistory(message, assistantMessage);

        } catch (error) {
            hideTyping();
            addMessage('system', 'Errore: ' + error.message);
        } finally {
            sendBtn.disabled = false;
            input.disabled = false;
            input.focus();
        }
    });

    // Model change handler
    document.getElementById('modelSelect').addEventListener('change', function () {
        if (confirm('Cambiando modello verrà resettata la conversazione. Continuare?')) {
            clearChat();
            saveConfig();
        } else {
            loadConfig();
        }
    });
});