const API_BASE = ""; // Cùng origin với Server
const NOTIFICATION_HUB_URL = "http://localhost:5002/hubs/notifications";

let connection = null;
let currentStudentId = 1;

async function connectAndLoad() {
    currentStudentId = parseInt(document.getElementById("studentId").value) || 1;
    await loadAssignments();
    await loadSubmissions();
    await connectSignalR();
}

async function loadAssignments() {
    const res = await fetch(`${API_BASE}/assignments`);
    const data = await res.json();

    const listEl = document.getElementById("assignmentList");
    const selectEl = document.getElementById("selectedAssignment");
    listEl.innerHTML = "";
    selectEl.innerHTML = "";

    data.forEach(a => {
        listEl.innerHTML += `
            <div class="item">
                <div class="item-header"><strong>#${a.id} ${a.title}</strong></div>
                <div style="font-size:13px;color:#4b5563">${a.description ?? ""}</div>
            </div>`;
        selectEl.innerHTML += `<option value="${a.id}">#${a.id} - ${a.title}</option>`;
    });
}

async function loadSubmissions() {
    const res = await fetch(`${API_BASE}/students/${currentStudentId}/submissions`);
    const data = await res.json();
    const listEl = document.getElementById("submissionList");

    if (data.length === 0) {
        listEl.innerHTML = `<p style="color:#6b7280;font-size:14px;">Chưa có bài nộp nào.</p>`;
        return;
    }

    listEl.innerHTML = data.map(s => `
        <div class="item" id="sub-${s.id}">
            <div class="item-header">
                <strong>Submission #${s.id} (Bài tập #${s.assignmentId})</strong>
                <span class="badge status-${s.status}">${s.status}</span>
            </div>
            <div style="font-size:13px;color:#374151;margin-bottom:4px;">${s.content}</div>
            ${s.score !== null
                ? `<div style="font-size:13px;color:#166534;"><strong>Điểm: ${s.score}</strong> — ${s.feedback ?? ""}</div>`
                : `<div style="font-size:12px;color:#6b7280;">Đang chờ Worker chấm...</div>`}
        </div>
    `).join("");
}

async function submitAssignment(event) {
    event.preventDefault();
    const assignmentId = document.getElementById("selectedAssignment").value;
    const content = document.getElementById("content").value.trim();

    const res = await fetch(`${API_BASE}/assignments/${assignmentId}/submissions`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ studentId: currentStudentId, content })
    });

    if (res.ok) {
        const created = await res.json();
        document.getElementById("content").value = "";
        showToast(`Đã nộp bài #${created.id} (Trạng thái: ${created.status})`);
        await loadSubmissions();
    } else {
        const err = await res.json();
        showToast(`Lỗi: ${err.message || "Không thể nộp bài"}`);
    }
}

async function connectSignalR() {
    const statusEl = document.getElementById("hubStatus");

    if (connection) {
        await connection.stop();
    }

    connection = new signalR.HubConnectionBuilder()
        .withUrl(NOTIFICATION_HUB_URL)
        .withAutomaticReconnect()
        .build();

    connection.on("SubmissionGraded", async (evt) => {
        showToast(`✅ Bài #${evt.submissionId} đã chấm xong! Điểm: ${evt.score}`);
        await loadSubmissions();
    });

    try {
        await connection.start();
        await connection.invoke("JoinStudentGroup", currentStudentId);
        statusEl.textContent = `Đã kết nối (SV #${currentStudentId})`;
        statusEl.className = "badge badge-online";
    } catch (err) {
        console.error(err);
        statusEl.textContent = "Lỗi kết nối SignalR";
        statusEl.className = "badge badge-offline";
    }
}

function showToast(msg) {
    const toast = document.getElementById("toast");
    toast.textContent = msg;
    toast.classList.remove("hidden");
    setTimeout(() => toast.classList.add("hidden"), 4000);
}

// Tự động kết nối khi mở trang
connectAndLoad();
