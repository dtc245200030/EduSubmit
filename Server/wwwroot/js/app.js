const API_BASE = "";
const NOTIFICATION_HUB_URL = "http://localhost:5002/hubs/notifications";

let connection = null;
let currentStudentId = 1;
let selectedAssignmentId = null;
let submissionsCache = [];
let currentFilter = "ALL";
let pollTimer = null;

function escapeHtml(text) {
    return String(text ?? "")
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;");
}

// Đọc field an toàn dù API trả camelCase hay PascalCase
function pick(obj, ...keys) {
    for (const k of keys) {
        if (obj && obj[k] !== undefined && obj[k] !== null) return obj[k];
    }
    return null;
}

function updateEditorStats() {
    const val = document.getElementById("content").value;
    const lines = val ? val.split("\n").length : 0;
    document.getElementById("editorStats").textContent = `${lines} dòng · ${val.length} ký tự`;
}

async function connectAndLoad() {
    currentStudentId = parseInt(document.getElementById("studentId").value, 10) || 1;
    await loadAssignments();
    await loadSubmissions();
    await connectSignalR();
}

async function loadAssignments() {
    try {
        const res = await fetch(`${API_BASE}/assignments`);
        const data = await res.json();

        document.getElementById("assignmentCount").textContent = `${data.length} bài`;
        const listEl = document.getElementById("assignmentList");
        const selectEl = document.getElementById("selectedAssignment");

        if (!data.length) {
            listEl.innerHTML = `<div class="empty-state">Chưa có bài tập nào trong hệ thống.</div>`;
            selectEl.innerHTML = "";
            return;
        }

        if (!selectedAssignmentId) {
            selectedAssignmentId = pick(data[0], "id", "Id");
        }

        listEl.innerHTML = data.map(a => {
            const id = pick(a, "id", "Id");
            const title = pick(a, "title", "Title") ?? "";
            const desc = pick(a, "description", "Description") ?? "";
            return `
                <div class="item ${id === selectedAssignmentId ? "selected" : ""}" onclick="selectAssignment(${id})">
                    <div class="item-title">#${id} · ${escapeHtml(title)}</div>
                    <div class="item-desc">${escapeHtml(desc)}</div>
                </div>
            `;
        }).join("");

        selectEl.innerHTML = data.map(a => {
            const id = pick(a, "id", "Id");
            const title = pick(a, "title", "Title") ?? "";
            return `<option value="${id}" ${id === selectedAssignmentId ? "selected" : ""}>#${id} — ${escapeHtml(title)}</option>`;
        }).join("");
    } catch (err) {
        console.error("Load assignments error:", err);
        showToast("Không thể tải danh sách bài tập từ Server.");
    }
}

function selectAssignment(id) {
    selectedAssignmentId = id;
    document.getElementById("selectedAssignment").value = id;
    document.querySelectorAll("#assignmentList .item").forEach(el => {
        el.classList.toggle("selected", el.getAttribute("onclick") === `selectAssignment(${id})`);
    });
}

async function loadSubmissions() {
    try {
        const res = await fetch(`${API_BASE}/students/${currentStudentId}/submissions`);
        submissionsCache = await res.json();
        updateKpis();
        renderSubmissions();
        managePolling();
    } catch (err) {
        console.error("Load submissions error:", err);
    }
}

function updateKpis() {
    const total = submissionsCache.length;
    const pending = submissionsCache.filter(s => {
        const st = pick(s, "status", "Status");
        return st === "Submitted" || st === "Grading";
    }).length;
    const graded = submissionsCache.filter(s => pick(s, "score", "Score") !== null);

    document.getElementById("kpiTotal").textContent = total;
    document.getElementById("kpiPending").textContent = pending;
    document.getElementById("kpiGraded").textContent = graded.length;

    if (graded.length > 0) {
        const avg = graded.reduce((sum, s) => sum + Number(pick(s, "score", "Score")), 0) / graded.length;
        document.getElementById("kpiAvg").textContent = avg.toFixed(2);
    } else {
        document.getElementById("kpiAvg").textContent = "—";
    }
}

function setFilter(filter) {
    currentFilter = filter;
    document.querySelectorAll("#filterGroup .filter-btn").forEach(btn => {
        btn.classList.toggle("active", btn.dataset.filter === filter);
    });
    renderSubmissions();
}

function renderSubmissions() {
    const listEl = document.getElementById("submissionList");
    const filtered = submissionsCache.filter(s => {
        const st = pick(s, "status", "Status");
        if (currentFilter === "ALL") return true;
        if (currentFilter === "PENDING") return st === "Submitted" || st === "Grading";
        return st === currentFilter;
    });

    if (!filtered.length) {
        listEl.innerHTML = `<div class="empty-state">Chưa có bài nộp nào ở mục này.</div>`;
        return;
    }

    listEl.innerHTML = filtered.map(s => {
        const id = pick(s, "id", "Id");
        const assignmentId = pick(s, "assignmentId", "AssignmentId");
        const status = pick(s, "status", "Status") ?? "Submitted";
        const content = pick(s, "content", "Content") ?? "";
        const score = pick(s, "score", "Score");
        const feedback = pick(s, "feedback", "Feedback") ?? "Đã hoàn tất chấm điểm.";
        const submittedAt = pick(s, "submittedAt", "SubmittedAt");
        const timeStr = submittedAt ? new Date(submittedAt).toLocaleString("vi-VN") : "";

        // Huy hiệu điểm đổi màu theo mức điểm: <5 đỏ, <8 vàng, >=8 xanh lá
        let scoreBadge = "";
        if (score !== null && score !== undefined) {
            const num = Number(score);
            const levelClass = num < 5 ? "score-low" : (num < 8 ? "score-mid" : "");
            scoreBadge = `
                <div class="score-pill ${levelClass}">
                    <span class="score-num">${num.toFixed(2)}</span>
                    <span class="score-max">/10</span>
                </div>`;
        }

        const footerHtml = (score !== null && score !== undefined)
            ? `<span class="sub-feedback">💬 ${escapeHtml(feedback)}</span>`
            : `<span class="sub-waiting"><span class="spin"></span>Worker đang chấm qua RabbitMQ...</span>`;

        return `
            <article class="sub-card is-${status}" id="sub-${id}">
                <div class="sub-top">
                    <div class="sub-title-group">
                        <div class="sub-title">Submission #${id} · Bài tập #${assignmentId}</div>
                        <div class="sub-meta">${timeStr}</div>
                    </div>
                    <div class="sub-top-right">
                        ${scoreBadge}
                        <span class="badge status-${status}">${status}</span>
                    </div>
                </div>
                <div class="sub-code-wrap">
                    <div class="sub-code-bar">
                        <span>submission-${id}.cs</span>
                        <span>${content.length} ký tự</span>
                    </div>
                    <pre class="sub-code">${escapeHtml(content)}</pre>
                </div>
                <div class="sub-footer">${footerHtml}</div>
            </article>
        `;
    }).join("");
}

function managePolling() {
    const hasPending = submissionsCache.some(s => {
        const st = pick(s, "status", "Status");
        return st === "Submitted" || st === "Grading";
    });

    if (hasPending && !pollTimer) {
        pollTimer = setInterval(loadSubmissions, 3000);
    } else if (!hasPending && pollTimer) {
        clearInterval(pollTimer);
        pollTimer = null;
    }
}

async function submitAssignment(event) {
    event.preventDefault();
    const btn = document.getElementById("btnSubmit");
    const assignmentId = document.getElementById("selectedAssignment").value;
    const content = document.getElementById("content").value.trim();
    if (!content) return;

    btn.disabled = true;
    try {
        const res = await fetch(`${API_BASE}/assignments/${assignmentId}/submissions`, {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ studentId: currentStudentId, content })
        });

        if (res.ok) {
            const created = await res.json();
            const cid = pick(created, "id", "Id");
            const cst = pick(created, "status", "Status");
            document.getElementById("content").value = "";
            updateEditorStats();
            showToast(`Đã nộp bài #${cid} — Trạng thái: ${cst}`);
            await loadSubmissions();
        } else {
            const err = await res.json();
            showToast(`Lỗi: ${err.message || "Không thể nộp bài"}`);
        }
    } finally {
        btn.disabled = false;
    }
}

async function connectSignalR() {
    const statusEl = document.getElementById("hubStatus");
    if (connection) {
        try { await connection.stop(); } catch {}
    }

    connection = new signalR.HubConnectionBuilder()
        .withUrl(NOTIFICATION_HUB_URL)
        .withAutomaticReconnect()
        .build();

    connection.on("SubmissionGraded", async (evt) => {
        const sid = pick(evt, "submissionId", "SubmissionId");
        const sc = pick(evt, "score", "Score");
        showToast(`✅ Bài #${sid} đã chấm xong! Điểm: ${Number(sc).toFixed(2)}/10`);
        await loadSubmissions();
    });

    try {
        await connection.start();
        await connection.invoke("JoinStudentGroup", currentStudentId);
        statusEl.textContent = `SignalR · SV #${currentStudentId}`;
        statusEl.className = "badge badge-online";
    } catch (err) {
        console.error(err);
        statusEl.textContent = "SignalR Offline (Auto-poll)";
        statusEl.className = "badge badge-offline";
    }
}

let toastTimer = null;
function showToast(msg) {
    const toast = document.getElementById("toast");
    toast.textContent = msg;
    toast.classList.remove("hidden");
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => toast.classList.add("hidden"), 4000);
}
let activeDetailId = null;

async function lookupSubmission(event) {
    event.preventDefault();
    const id = parseInt(document.getElementById("lookupId").value, 10);
    if (!id) return;
    await openSubmissionDetail(id);
}

async function openSubmissionDetail(id) {
    activeDetailId = id;
    const modal = document.getElementById("detailModal");
    const body = document.getElementById("modalBody");
    const title = document.getElementById("modalTitle");
    const refreshBtn = document.getElementById("btnRefreshDetail");

    title.textContent = `Chi tiết bài nộp #${id}`;
    refreshBtn.onclick = () => openSubmissionDetail(id);
    modal.classList.remove("hidden");
    body.innerHTML = `<div class="sub-waiting"><span class="spin"></span>Đang tải từ GET /submissions/${id}...</div>`;

    try {
        const res = await fetch(`${API_BASE}/submissions/${id}`);
        if (res.status === 404) {
            const err = await res.json().catch(() => ({}));
            body.innerHTML = `<div class="detail-error">❌ ${escapeHtml(err.message || `Không tìm thấy bài nộp #${id}.`)}</div>`;
            return;
        }
        if (!res.ok) {
            body.innerHTML = `<div class="detail-error">⚠️ Lỗi server (${res.status}) khi lấy thông tin bài nộp #${id}.</div>`;
            return;
        }

        const s = await res.json();
        const status = pick(s, "status", "Status") ?? "Submitted";
        const assignmentId = pick(s, "assignmentId", "AssignmentId") ?? "—";
        const studentId = pick(s, "studentId", "StudentId") ?? "—";
        const content = pick(s, "content", "Content") ?? "";
        const score = pick(s, "score", "Score");
        const feedback = pick(s, "feedback", "Feedback") ?? "Chưa có nhận xét từ Worker.";
        const submittedAt = pick(s, "submittedAt", "SubmittedAt");
        const timeStr = submittedAt ? new Date(submittedAt).toLocaleString("vi-VN") : "—";

        const stepSubmitted = status === "Submitted" ? "active" : "done";
        const stepGrading = status === "Grading" ? "active" : (status === "Graded" ? "done" : "");
        const stepGraded = status === "Graded" ? "done" : "";

        const scoreText = (score !== null && score !== undefined)
            ? `${Number(score).toFixed(2)} / 10`
            : "Đang chờ chấm";

        body.innerHTML = `
            <div class="status-stepper">
                <div class="step-box ${stepSubmitted}">1. Submitted</div>
                <div class="step-box ${stepGrading}">2. Grading</div>
                <div class="step-box ${stepGraded}">3. Graded</div>
            </div>

            <div class="detail-meta-grid">
                <div class="detail-kv"><span>Submission ID</span><strong>#${id}</strong></div>
                <div class="detail-kv"><span>Trạng thái</span><strong>${escapeHtml(status)}</strong></div>
                <div class="detail-kv"><span>Assignment / Student</span><strong>BT #${assignmentId} · SV #${studentId}</strong></div>
                <div class="detail-kv"><span>Điểm số</span><strong>${scoreText}</strong></div>
                <div class="detail-kv" style="grid-column: span 2;"><span>Thời gian nộp</span><strong>${timeStr}</strong></div>
            </div>

            <div class="sub-code-wrap">
                <div class="sub-code-bar">
                    <span>submission-${id}.cs</span>
                    <span>${content.length} ký tự</span>
                </div>
                <pre class="sub-code detail-code">${escapeHtml(content)}</pre>
            </div>

            <div class="sub-footer">
                <span class="sub-feedback">💬 ${escapeHtml(feedback)}</span>
            </div>
        `;
    } catch (err) {
        console.error(err);
        body.innerHTML = `<div class="detail-error">⚠️ Không thể kết nối tới Server.</div>`;
    }
}

function closeDetailModal() {
    document.getElementById("detailModal").classList.add("hidden");
    activeDetailId = null;
}

function handleBackdropClick(event) {
    if (event.target.id === "detailModal") closeDetailModal();
}

document.addEventListener("keydown", (e) => {
    if (e.key === "Escape") closeDetailModal();
});


connectAndLoad();
