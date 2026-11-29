(() => {
    const D = window.HamNavaDashboard;
    const root = document.getElementById('weekly-select-root');
    if (!root) return;

    const weekTitleEl = document.getElementById('ws-week-title');
    const weekDaysEl = document.getElementById('ws-week-days');
    const prevBtn = document.getElementById('ws-prev-week-btn');
    const currentBtn = document.getElementById('ws-current-week-btn');
    const nextBtn = document.getElementById('ws-next-week-btn');

    const dayBadgeEl = document.getElementById('ws-selected-day-badge');
    const slotsGridEl = document.getElementById('ws-slots-grid');
    const summaryBoxEl = document.getElementById('ws-summary-box');
    const confirmBtn = document.getElementById('ws-confirm-btn');

    const teacherName = root.dataset.teacher || '';
    const instrumentName = root.dataset.instrument || '';
    const todayJalali = root.dataset.today || '';

    let currentWeekData = null;
    let selectedDay = null;
    let selectedSlot = null;

    function updateSummary() {
        if (!summaryBoxEl) return;
        if (!selectedDay || !selectedSlot) {
            summaryBoxEl.innerHTML = '<div class="hn-empty" style="padding:14px;">پس از انتخاب روز و ساعت، جزئیات برنامه هفتگی کلاس شما در اینجا نمایش داده می‌شود.</div>';
            if (confirmBtn) confirmBtn.disabled = true;
            return;
        }

        summaryBoxEl.innerHTML = `
            <div style="display:flex; flex-direction:column; gap:8px; font-size:0.88rem;">
                <div><strong>نام استاد:</strong> ${selectedSlot.teacherName || teacherName}</div>
                <div><strong>ساز:</strong> ${instrumentName}</div>
                <div><strong>روز هفته:</strong> ${selectedDay.dayOfWeekName}</div>
                <div><strong>ساعت کلاس:</strong> ${selectedSlot.startTimeFa} تا ${selectedSlot.endTimeFa} (${D.toPersianDigits(selectedSlot.durationMinutes)} دقیقه)</div>
                <div><strong>تکرار:</strong> هر هفته</div>
                <div><strong>تاریخ شروع کلاس:</strong> ${selectedDay.jalaliDateFa}</div>
                ${selectedSlot.roomName ? `<div><strong>اتاق:</strong> ${selectedSlot.roomName}</div>` : ''}
            </div>
        `;
        if (confirmBtn) confirmBtn.disabled = false;
    }

    function renderDaySlots(day) {
        selectedDay = day;
        selectedSlot = null;
        updateSummary();

        if (dayBadgeEl) {
            dayBadgeEl.textContent = day ? `${day.dayOfWeekName} ${day.jalaliDateFa}` : 'ابتدا یک روز را انتخاب کنید';
        }

        if (!slotsGridEl) return;
        if (!day || !day.slots || day.slots.length === 0) {
            slotsGridEl.innerHTML = '<div class="hn-empty" style="grid-column:1/-1;">برای این روز ساعت آزادی موجود نیست.</div>';
            return;
        }

        slotsGridEl.innerHTML = '';
        day.slots.forEach((slot) => {
            const card = document.createElement('button');
            card.type = 'button';
            card.className = 'hn-slot-card';
            card.innerHTML = `
                <div style="font-weight:700; color:var(--hn-espresso); font-size:0.95rem;">${slot.startTimeFa} تا ${slot.endTimeFa}</div>
                <div style="font-size:0.78rem; color:var(--hn-text-muted); margin-top:4px;">${D.toPersianDigits(slot.durationMinutes)} دقیقه (هر هفته)</div>
                ${slot.roomName ? `<div style="font-size:0.76rem; color:var(--hn-teal-deep); margin-top:4px;">${slot.roomName}</div>` : ''}
            `;
            card.addEventListener('click', () => {
                slotsGridEl.querySelectorAll('.hn-slot-card').forEach((c) => c.classList.remove('is-selected'));
                card.classList.add('is-selected');
                selectedSlot = slot;
                updateSummary();
            });
            slotsGridEl.appendChild(card);
        });
    }

    function renderWeek(data) {
        currentWeekData = data;
        selectedDay = null;
        selectedSlot = null;
        updateSummary();

        if (weekTitleEl) weekTitleEl.textContent = D.toPersianDigits(data.weekTitle || '');
        if (prevBtn) prevBtn.disabled = !data.canGoPrevWeek;

        if (!weekDaysEl) return;
        weekDaysEl.innerHTML = '';

        const days = data.days || [];
        days.forEach((day) => {
            const card = document.createElement('button');
            card.type = 'button';
            card.className = [
                'hn-ws-day-card',
                day.isToday ? 'is-today' : '',
                day.isSelectable ? 'is-available' : 'is-disabled'
            ].filter(Boolean).join(' ');
            card.disabled = !day.isSelectable;

            const statusText = day.isSelectable
                ? `${D.toPersianDigits(day.slots.length)} زمان آزاد`
                : (day.unavailableReason || 'بدون ظرفیت');

            card.innerHTML = `
                <div class="hn-ws-day-name">${day.dayOfWeekName}</div>
                <div class="hn-ws-day-date">${day.jalaliDateFa}</div>
                <div class="hn-ws-day-status">${statusText}</div>
            `;

            if (day.isSelectable) {
                card.addEventListener('click', () => {
                    weekDaysEl.querySelectorAll('.hn-ws-day-card').forEach((c) => c.classList.remove('is-selected'));
                    card.classList.add('is-selected');
                    renderDaySlots(day);
                });
            }

            weekDaysEl.appendChild(card);
        });

        const firstSelectable = days.find((d) => d.isSelectable);
        if (firstSelectable) {
            const firstBtn = weekDaysEl.querySelector('.hn-ws-day-card.is-available');
            firstBtn?.classList.add('is-selected');
            renderDaySlots(firstSelectable);
        } else {
            if (dayBadgeEl) dayBadgeEl.textContent = 'بدون روز دارای ظرفیت در این هفته';
            if (slotsGridEl) {
                slotsGridEl.innerHTML = '<div class="hn-empty" style="grid-column:1/-1;">در این هفته ظرفیت آزادی برای استاد شما ثبت نشده است. هفته بعد را بررسی کنید.</div>';
            }
        }
    }

    async function loadWeek(jalaliDate) {
        if (weekDaysEl) weekDaysEl.innerHTML = '<div class="hn-empty" style="grid-column:1/-1;">در حال دریافت برنامه هفتگی استاد...</div>';
        const url = `/Student/Dashboard/GetWeeklySchedule?jalaliDate=${encodeURIComponent(D.toEnglishDigits(jalaliDate || todayJalali))}`;
        const res = await fetch(url);
        const data = await res.json().catch(() => null);
        if (!res.ok || !data?.success) {
            D.showToast(data?.message || 'خطا در دریافت برنامه هفتگی.', 'error');
            return;
        }
        renderWeek(data);
    }

    prevBtn?.addEventListener('click', () => {
        if (currentWeekData?.canGoPrevWeek) {
            loadWeek(currentWeekData.prevWeekJalali);
        }
    });

    nextBtn?.addEventListener('click', () => {
        if (currentWeekData?.nextWeekJalali) {
            loadWeek(currentWeekData.nextWeekJalali);
        }
    });

    currentBtn?.addEventListener('click', () => {
        loadWeek(todayJalali);
    });

    confirmBtn?.addEventListener('click', async () => {
        if (!selectedDay || !selectedSlot) return;
        confirmBtn.disabled = true;
        try {
            const res = await D.postJson('/Student/Dashboard/RegisterWeeklySchedule', {
                jalaliDate: selectedDay.jalaliDate,
                startTime: selectedSlot.startTime,
                roomId: selectedSlot.roomId || null
            });
            D.showToast(res.message, res.success ? 'success' : 'error');
            if (res.success) {
                setTimeout(() => { window.location.href = '/Calendar'; }, 950);
            } else {
                loadWeek(currentWeekData?.anchorJalali || todayJalali);
            }
        } catch {
            confirmBtn.disabled = false;
        }
    });

    const initialEl = document.getElementById('ws-initial-week');
    if (initialEl) {
        try {
            const initialData = JSON.parse(initialEl.textContent || '{}');
            if (initialData && initialData.days) {
                renderWeek(initialData);
                return;
            }
        } catch {
            // Fallback to fetch
        }
    }
    loadWeek(todayJalali);
})();
