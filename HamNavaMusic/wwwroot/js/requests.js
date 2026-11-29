(() => {
    const D = window.HamNavaDashboard;

    // ---------------------------------------------------------
    // 1. Excused Absence Requests (/Requests/Absence)
    // ---------------------------------------------------------
    const absForm = document.getElementById('req-absence-multi-form');
    if (absForm) {
        const checkboxes = Array.from(document.querySelectorAll('.js-abs-session-cb'));
        const countBadge = document.getElementById('abs-selected-count');
        const summaryBox = document.getElementById('abs-summary-box');
        const submitBtn = document.getElementById('abs-submit-btn');
        const confirmPanel = document.getElementById('abs-confirm-panel');
        const confirmList = document.getElementById('abs-confirm-list');
        const confirmSubmitBtn = document.getElementById('abs-confirm-submit');
        const confirmCancelBtn = document.getElementById('abs-confirm-cancel');

        function getSelectedSessions() {
            return checkboxes
                .filter((cb) => cb.checked)
                .map((cb) => {
                    const card = cb.closest('.hn-req-session-card');
                    return {
                        id: Number(cb.value),
                        date: card?.dataset.date || '',
                        weekday: card?.dataset.weekday || '',
                        time: card?.dataset.time || '',
                        instrument: card?.dataset.instrument || '',
                        teacher: card?.dataset.teacher || ''
                    };
                });
        }

        function refreshAbsenceSummary() {
            checkboxes.forEach((cb) => {
                cb.closest('.hn-req-session-card')?.classList.toggle('is-selected', cb.checked);
            });

            const selected = getSelectedSessions();
            if (countBadge) {
                countBadge.textContent = `${D.toPersianDigits(selected.length)} جلسه انتخاب‌شده`;
            }

            if (confirmPanel) confirmPanel.style.display = 'none';
            if (submitBtn) submitBtn.disabled = selected.length === 0;

            if (!summaryBox) return;
            if (selected.length === 0) {
                summaryBox.innerHTML = '<div class="hn-empty" style="padding:14px;">هنوز جلسه‌ای انتخاب نشده است. از فهرست سمت راست یک یا چند جلسه واجد شرایط را انتخاب کنید.</div>';
                return;
            }

            summaryBox.innerHTML = `
                <div class="hn-req-summary-title">جلسات انتخاب‌شده برای غیبت موجه:</div>
                <ul class="hn-req-summary-list">
                    ${selected.map((s) => `
                        <li>
                            <strong>${s.weekday} ${s.date}</strong> — ${s.time}
                            <span class="hn-req-summary-sub">(${s.instrument} | استاد ${s.teacher})</span>
                        </li>
                    `).join('')}
                </ul>
            `;
        }

        checkboxes.forEach((cb) => cb.addEventListener('change', refreshAbsenceSummary));

        absForm.addEventListener('submit', (e) => {
            e.preventDefault();
            const selected = getSelectedSessions();
            if (selected.length === 0) {
                D.showToast('لطفاً حداقل یک جلسه را انتخاب کنید.', 'error');
                return;
            }
            if (confirmList && confirmPanel) {
                confirmList.innerHTML = selected
                    .map((s) => `<li>${s.weekday} ${s.date} (${s.time}) — ${s.instrument}</li>`)
                    .join('');
                confirmPanel.style.display = 'block';
                submitBtn.style.display = 'none';
            }
        });

        confirmCancelBtn?.addEventListener('click', () => {
            if (confirmPanel) confirmPanel.style.display = 'none';
            if (submitBtn) submitBtn.style.display = '';
        });

        confirmSubmitBtn?.addEventListener('click', async () => {
            const selected = getSelectedSessions();
            if (selected.length === 0) return;

            confirmSubmitBtn.disabled = true;
            try {
                const res = await D.postJson('/Requests/SubmitAbsenceBatch', {
                    sessionIds: selected.map((s) => s.id),
                    reason: document.getElementById('abs-reason')?.value || ''
                });
                D.showToast(res.message, res.success ? 'success' : 'error');
                if (res.success) setTimeout(() => location.reload(), 800);
            } finally {
                confirmSubmitBtn.disabled = false;
            }
        });
    }

    // ---------------------------------------------------------
    // 2. Class Rescheduling Requests (/Requests/Reschedule)
    // ---------------------------------------------------------
    const workspace = document.getElementById('resched-workspace');
    if (workspace) {
        const classCards = Array.from(document.querySelectorAll('.js-resched-class'));
        const weekGrid = document.getElementById('resched-week-grid');
        const planBadge = document.getElementById('resched-plan-badge');
        const summaryBox = document.getElementById('resched-summary-box');
        const submitBtn = document.getElementById('resched-submit-btn');
        const form = document.getElementById('req-resched-v2-form');

        let selectedClass = null;
        let selectedSlot = null;

        function updateRescheduleSummary() {
            if (!summaryBox) return;
            if (!selectedClass || !selectedSlot) {
                summaryBox.innerHTML = '<div class="hn-empty" style="padding:14px;">پس از انتخاب یکی از ساعت‌های شروع در تقویم هفتگی، جزئیات زمان فعلی و زمان پیشنهادی جدید در اینجا نمایش داده می‌شود.</div>';
                if (submitBtn) submitBtn.disabled = true;
                return;
            }

            summaryBox.innerHTML = `
                <div class="hn-req-compare-grid">
                    <div class="hn-req-compare-col">
                        <span class="hn-req-compare-badge">زمان فعلی کلاس</span>
                        <strong>${selectedClass.weekday} ${selectedClass.date}</strong>
                        <div>ساعت: ${selectedClass.time}</div>
                        <div>ساز: ${selectedClass.instrument}</div>
                        <div>استاد: ${selectedClass.teacher}</div>
                    </div>
                    <div class="hn-req-compare-col is-proposed">
                        <span class="hn-req-compare-badge is-proposed">زمان پیشنهادی جدید</span>
                        <strong>${selectedSlot.dayOfWeekName} ${selectedSlot.jalaliDateFa}</strong>
                        <div>ساعت شروع: ${selectedSlot.startTimeFa} (مدت ${selectedSlot.durationMinutesFa} دقیقه)</div>
                        <div>استاد: ${selectedSlot.teacherName}</div>
                        ${selectedSlot.roomName ? `<div>اتاق: ${selectedSlot.roomName}</div>` : ''}
                    </div>
                </div>
            `;
            if (submitBtn) submitBtn.disabled = false;
        }

        async function loadWeekSchedule() {
            if (!selectedClass || !weekGrid) return;
            weekGrid.innerHTML = '<div class="hn-empty">در حال بارگذاری تقویم هفتگی...</div>';
            selectedSlot = null;
            updateRescheduleSummary();

            const url = `/Requests/GetRescheduleWeek?sessionId=${selectedClass.id}`;
            const res = await fetch(url);
            const data = await res.json().catch(() => null);
            if (!res.ok || !data?.success) {
                weekGrid.innerHTML = `<div class="hn-empty">${data?.message || 'خطا در بارگذاری تقویم هفتگی.'}</div>`;
                return;
            }

            if (planBadge) {
                planBadge.textContent = `تایم‌های ${data.durationMinutesFa} دقیقه‌ای`;
            }

            weekGrid.innerHTML = data.days.map((day) => {
                const slotsHtml = day.slots && day.slots.length > 0
                    ? day.slots.map((s) => `
                        <button type="button"
                                class="hn-resched-slot-btn js-resched-slot"
                                data-slot='${JSON.stringify(s).replace(/'/g, '&#39;')}'>
                            <span class="hn-ltr">${s.startTimeFa}</span>
                            ${s.isDifferentTeacher ? `<small class="hn-resched-diff-teacher">استاد ${s.teacherName}</small>` : ''}
                        </button>
                    `).join('')
                    : '<div class="hn-resched-day-none">تایم خالی ندارد</div>';

                return `
                    <div class="hn-resched-week-col ${day.isToday ? 'is-today' : ''}">
                        <div class="hn-resched-week-head">
                            <strong>${day.dayOfWeekName}</strong>
                            <span>${day.jalaliDateFa}</span>
                        </div>
                        <div class="hn-resched-week-body">
                            ${slotsHtml}
                        </div>
                    </div>
                `;
            }).join('');

            weekGrid.querySelectorAll('.js-resched-slot').forEach((btn) => {
                btn.addEventListener('click', () => {
                    weekGrid.querySelectorAll('.js-resched-slot').forEach((x) => x.classList.remove('is-selected'));
                    btn.classList.add('is-selected');
                    selectedSlot = JSON.parse(btn.dataset.slot);
                    updateRescheduleSummary();
                });
            });
        }

        classCards.forEach((card) => {
            card.addEventListener('click', () => {
                classCards.forEach((c) => c.classList.remove('is-selected'));
                card.classList.add('is-selected');
                selectedClass = {
                    id: Number(card.dataset.sessionId),
                    date: card.dataset.date,
                    weekday: card.dataset.weekday,
                    time: card.dataset.time,
                    instrument: card.dataset.instrument,
                    teacher: card.dataset.teacher,
                    room: card.dataset.room,
                    duration: card.dataset.duration
                };
                workspace.style.display = '';
                loadWeekSchedule();
            });
        });

        form?.addEventListener('submit', async (e) => {
            e.preventDefault();
            if (!selectedClass || !selectedSlot) {
                D.showToast('لطفاً کلاس و زمان پیشنهادی جدید را انتخاب کنید.', 'error');
                return;
            }
            submitBtn.disabled = true;
            try {
                const res = await D.postJson('/Requests/SubmitReschedule', {
                    sessionId: selectedClass.id,
                    proposedTeacherId: selectedSlot.teacherId,
                    proposedJalaliDate: selectedSlot.jalaliDate,
                    proposedStartTime: selectedSlot.startTime,
                    proposedRoomId: selectedSlot.roomId || null,
                    reason: document.getElementById('resched-reason')?.value || ''
                });
                D.showToast(res.message, res.success ? 'success' : 'error');
                if (res.success) setTimeout(() => location.reload(), 850);
                else submitBtn.disabled = false;
            } catch {
                submitBtn.disabled = false;
            }
        });
    }

    // ---------------------------------------------------------
    // 3. Cancel & Review Actions (Shared)
    // ---------------------------------------------------------
    document.querySelectorAll('.js-req-cancel').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const res = await D.postJson('/Requests/Cancel', { requestId: Number(btn.dataset.id) });
            D.showToast(res.message, res.success ? 'success' : 'error');
            if (res.success) setTimeout(() => location.reload(), 650);
        });
    });

    document.querySelectorAll('.js-req-review').forEach((btn) => {
        btn.addEventListener('click', async () => {
            const requestId = Number(btn.dataset.id);
            const approve = btn.dataset.approve === 'true';
            const res = await D.postJson('/Requests/Review', {
                requestId,
                approve,
                reviewerNotes: approve ? 'تأیید شده' : 'رد شده'
            });
            D.showToast(res.message, res.success ? 'success' : 'error');
            if (res.success) setTimeout(() => location.reload(), 650);
        });
    });
})();
