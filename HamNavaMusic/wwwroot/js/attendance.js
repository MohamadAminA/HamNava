(() => {
    const D = window.HamNavaDashboard;

    document.querySelectorAll('.js-att-edit').forEach((btn) => {
        btn.addEventListener('click', () => {
            const sessionId = Number(btn.dataset.sessionId);
            const student = btn.dataset.student;
            const date = btn.dataset.date;
            const currentStatus = btn.dataset.status;
            const isRecorded = btn.dataset.recorded === 'true';
            const notes = btn.dataset.notes || '';

            D.openModal(isRecorded ? 'اصلاح وضعیت حضور و غیاب' : 'ثبت حضور و غیاب جلسه', `
                <div style="padding:10px; border-radius:10px; background:var(--hn-surface-muted); font-size:0.86rem; margin-bottom:14px;">
                    <strong>هنرجو:</strong> ${student} • <strong>تاریخ:</strong> ${date}
                </div>
                <form id="att-record-form">
                    <div class="hn-field" style="margin-bottom:12px;">
                        <label class="hn-label">وضعیت حضور و غیاب</label>
                        <select id="att-new-status" class="hn-select" required>
                            <option value="1" ${currentStatus === '1' ? 'selected' : ''}>حاضر</option>
                            <option value="2" ${currentStatus === '2' ? 'selected' : ''}>غیبت موجه</option>
                            <option value="3" ${currentStatus === '3' ? 'selected' : ''}>غیبت غیرموجه</option>
                            <option value="4" ${currentStatus === '4' ? 'selected' : ''}>تعطیلی کلاس</option>
                            <option value="5" ${currentStatus === '5' ? 'selected' : ''}>لغو جلسه</option>
                            <option value="0" ${currentStatus === '0' ? 'selected' : ''}>در انتظار ثبت</option>
                        </select>
                    </div>
                    <div class="hn-field" style="margin-bottom:14px;">
                        <label class="hn-label">یادداشت جلسه</label>
                        <textarea id="att-notes" class="hn-textarea" placeholder="توضیح آموزشی یا اداری...">${notes}</textarea>
                    </div>
                    <button type="submit" class="hn-btn hn-btn-primary">ذخیره وضعیت</button>
                </form>
            `);

            document.getElementById('att-record-form')?.addEventListener('submit', async (e) => {
                e.preventDefault();
                const res = await D.postJson('/Attendance/Record', {
                    sessionId,
                    newStatus: Number(document.getElementById('att-new-status').value),
                    reason: document.getElementById('att-reason')?.value?.trim() || null,
                    notes: document.getElementById('att-notes')?.value || null
                });
                D.showToast(res.message, res.success ? 'success' : 'error');
                if (res.success) {
                    D.closeModal();
                    setTimeout(() => location.reload(), 650);
                }
            });
        });
    });

    document.querySelectorAll('.js-att-history').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const sessionId = Number(btn.dataset.sessionId);
            D.openModal('تاریخچه تغییرات حضور و غیاب', '<div class="hn-empty">در حال دریافت تاریخچه...</div>');
            const res = await fetch(`/Attendance/GetSessionHistory?sessionId=${sessionId}`);
            const data = await res.json().catch(() => null);
            if (!res.ok || !data?.success) {
                D.openModal('خطا', '<p>خطا در دریافت تاریخچه.</p>');
                return;
            }
            if (!data.history.length) {
                D.openModal('تاریخچه تغییرات حضور و غیاب', '<div class="hn-empty">هنوز تغییری برای این جلسه ثبت نشده است.</div>');
                return;
            }
            const rows = data.history.map((h) => `
                <div style="padding:10px; border-radius:10px; border:1px solid var(--hn-border); margin-bottom:8px; font-size:0.83rem;">
                    <div><strong>${h.previousStatusLabel} ← ${h.newStatusLabel}</strong></div>
                    <div style="color:var(--hn-text-muted); margin-top:3px;">تغییردهنده: ${h.changedByName} (${h.changedByRoleLabel}) • ${h.changedAtJalali}</div>
                    ${h.reason ? `<div style="margin-top:4px;">دلیل: ${h.reason}</div>` : ''}
                </div>
            `).join('');
            D.openModal('تاریخچه تغییرات حضور و غیاب (غیرقابل حذف)', rows);
        });
    });
})();
