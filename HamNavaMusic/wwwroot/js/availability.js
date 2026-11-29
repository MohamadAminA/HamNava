(() => {
    const D = window.HamNavaDashboard;
    const teacherId = Number(document.getElementById('avail-teacher-id')?.value || 0);

    const ruleForm = document.getElementById('avail-rule-form');
    ruleForm?.addEventListener('submit', async (e) => {
        e.preventDefault();
        const ruleIdVal = document.getElementById('rule-id').value;
        const payload = {
            ruleId: ruleIdVal ? Number(ruleIdVal) : null,
            teacherId,
            dayOfWeek: Number(document.getElementById('rule-day').value),
            startTime: document.getElementById('rule-start').value,
            endTime: document.getElementById('rule-end').value,
            durationMinutes: Number(document.getElementById('rule-duration').value),
            roomId: document.getElementById('rule-room').value ? Number(document.getElementById('rule-room').value) : null,
            isActive: document.getElementById('rule-active').checked,
            effectiveStartJalali: document.getElementById('rule-eff-start').value || null,
            effectiveEndJalali: document.getElementById('rule-eff-end').value || null
        };
        const res = await D.postJson('/Availability/SaveRule', payload);
        D.showToast(res.message, res.success ? 'success' : 'error');
        if (res.success) setTimeout(() => location.reload(), 650);
    });

    document.getElementById('rule-reset-btn')?.addEventListener('click', () => {
        document.getElementById('rule-id').value = '';
        ruleForm?.reset();
    });

    document.querySelectorAll('.js-edit-rule').forEach((btn) => {
        btn.addEventListener('click', () => {
            document.getElementById('rule-id').value = btn.dataset.id;
            document.getElementById('rule-day').value = btn.dataset.day;
            document.getElementById('rule-start').value = btn.dataset.start;
            document.getElementById('rule-end').value = btn.dataset.end;
            document.getElementById('rule-duration').value = btn.dataset.dur;
            document.getElementById('rule-room').value = btn.dataset.room || '';
            document.getElementById('rule-active').checked = btn.dataset.active === 'true';
            window.scrollTo({ top: 0, behavior: 'smooth' });
        });
    });

    document.querySelectorAll('.js-toggle-rule').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const res = await D.postJson('/Availability/ToggleRule', { ruleId: Number(btn.dataset.id) });
            D.showToast(res.message, res.success ? 'success' : 'error');
            if (res.success) setTimeout(() => location.reload(), 650);
        });
    });

    document.querySelectorAll('.js-delete-rule').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const res = await D.postJson('/Availability/DeleteRule', { ruleId: Number(btn.dataset.id) });
            D.showToast(res.message, res.success ? 'success' : 'error');
            if (res.success) setTimeout(() => location.reload(), 650);
        });
    });

    document.getElementById('avail-ex-form')?.addEventListener('submit', async (e) => {
        e.preventDefault();
        const res = await D.postJson('/Availability/AddException', {
            teacherId,
            exceptionJalaliDate: document.getElementById('ex-date').value,
            exceptionType: Number(document.getElementById('ex-type').value),
            startTime: document.getElementById('ex-start').value || null,
            endTime: document.getElementById('ex-end').value || null,
            roomId: null,
            description: document.getElementById('ex-desc').value || null
        });
        D.showToast(res.message, res.success ? 'success' : 'error');
        if (res.success) setTimeout(() => location.reload(), 650);
    });

    document.querySelectorAll('.js-delete-ex').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const res = await D.postJson('/Availability/DeleteException', { exceptionId: Number(btn.dataset.id) });
            D.showToast(res.message, res.success ? 'success' : 'error');
            if (res.success) setTimeout(() => location.reload(), 650);
        });
    });

    async function loadPreview() {
        const container = document.getElementById('preview-slots-container');
        const dateVal = document.getElementById('preview-date').value;
        container.innerHTML = '<div class="hn-empty" style="grid-column:1/-1;">در حال محاسبه...</div>';
        const res = await fetch(`/Availability/PreviewSlots?teacherId=${teacherId}&jalaliDate=${encodeURIComponent(D.toEnglishDigits(dateVal))}`);
        const data = await res.json().catch(() => null);
        if (!res.ok || !data?.success) {
            container.innerHTML = `<div class="hn-empty" style="grid-column:1/-1;">${data?.message || 'خطا در پیش‌نمایش'}</div>`;
            return;
        }
        if (!data.slots.length) {
            container.innerHTML = '<div class="hn-empty" style="grid-column:1/-1;">برای این تاریخ هیچ نوبت آزادی تولید نشد.</div>';
            return;
        }
        container.innerHTML = data.slots.map((s) => `
            <div class="hn-slot-card ${s.isBooked ? 'is-selected' : ''}" style="cursor:default;">
                <div style="font-weight:700; color:var(--hn-espresso);">${s.startTimeFa} تا ${s.endTimeFa}</div>
                <div style="font-size:0.78rem; color:var(--hn-text-muted);">${D.toPersianDigits(s.durationMinutes)} دقیقه • ${s.roomName || 'اتاق خودکار'}</div>
                <div style="margin-top:6px;">
                    <span class="hn-badge ${s.isBooked ? 'hn-badge--auth-abs' : 'hn-badge--present'}">
                        ${s.isBooked ? 'رزروشده: ' + (s.bookedStudentName || '') : 'آزاد برای رزرو'}
                    </span>
                </div>
            </div>
        `).join('');
    }

    document.getElementById('preview-btn')?.addEventListener('click', loadPreview);
})();
