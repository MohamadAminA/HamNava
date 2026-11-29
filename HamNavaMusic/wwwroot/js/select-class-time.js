(() => {
    const root = document.getElementById('sct-root');
    if (!root) return;

    const form = document.getElementById('select-class-time-form');
    const enrollmentSelect = document.getElementById('sct-enrollment-select');
    const enrollmentHidden = document.getElementById('sct-enrollment-id');
    const selectedDateHidden = document.getElementById('sct-selected-date-iso');
    const selectedStartHidden = document.getElementById('sct-selected-start-time');

    const prevMonthBtn = document.getElementById('sct-prev-month');
    const nextMonthBtn = document.getElementById('sct-next-month');
    const monthSelect = document.getElementById('sct-month-select');
    const firstAvailableBtn = document.getElementById('sct-first-available-btn');
    const calendarGrid = document.getElementById('sct-calendar-grid');

    const slotsDateBadge = document.getElementById('sct-slots-date-badge');
    const slotsContainer = document.getElementById('sct-slots-container');

    const summaryCard = document.getElementById('sct-summary-card');
    const summaryEmpty = document.getElementById('sct-summary-empty');
    const summaryDetails = document.getElementById('sct-summary-details');
    const summaryDateEl = document.getElementById('sct-summary-date');
    const summaryTimeEl = document.getElementById('sct-summary-time');
    const summaryRoomRow = document.getElementById('sct-summary-room-row');
    const summaryRoomEl = document.getElementById('sct-summary-room');

    const confirmBtn = document.getElementById('sct-confirm-btn');
    const confirmLabel = confirmBtn?.querySelector('.auth-btn-label');
    const confirmSpinner = confirmBtn?.querySelector('.auth-spinner');

    const alertBox = document.getElementById('sct-alert-box');
    const alertText = document.getElementById('sct-alert-text');
    const successBox = document.getElementById('sct-success-box');
    const successText = document.getElementById('sct-success-text');

    const tokenInput = form?.querySelector('input[name="__RequestVerificationToken"]');
    const getAntiForgery = () => (tokenInput ? tokenInput.value : '');

    let state = {
        enrollmentId: enrollmentHidden?.value ? Number(enrollmentHidden.value) : null,
        year: Number(root.dataset.year || 0),
        month: Number(root.dataset.month || 0),
        canGoPrev: root.dataset.canPrev === 'true',
        canGoNext: root.dataset.canNext === 'true',
        prevYear: Number(root.dataset.prevYear || 0),
        prevMonth: Number(root.dataset.prevMonth || 0),
        nextYear: Number(root.dataset.nextYear || 0),
        nextMonth: Number(root.dataset.nextMonth || 0),
        firstAvailableDateIso: root.dataset.firstAvailableIso || '',
        selectedDateIso: selectedDateHidden?.value || '',
        selectedDateLongFa: slotsDateBadge?.textContent?.trim() || '',
        selectedStartTime: selectedStartHidden?.value || '',
        selectedEndTimeFa: '',
        selectedStartTimeFa: '',
        selectedRoomName: '',
        isSubmitting: false
    };

    function showError(message) {
        if (successBox) successBox.classList.add('is-hidden');
        if (!alertBox || !alertText) return;
        alertText.textContent = message || '';
        alertBox.classList.toggle('is-hidden', !message);
        if (message) {
            alertBox.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
        }
    }

    function showSuccess(message) {
        if (alertBox) alertBox.classList.add('is-hidden');
        if (!successBox || !successText) return;
        successText.textContent = message || '';
        successBox.classList.toggle('is-hidden', !message);
    }

    function setSubmitting(loading) {
        state.isSubmitting = loading;
        if (confirmBtn) {
            confirmBtn.disabled = loading || !state.selectedDateIso || !state.selectedStartTime;
        }
        if (confirmSpinner) {
            confirmSpinner.classList.toggle('is-hidden', !loading);
        }
        if (confirmLabel) {
            confirmLabel.textContent = loading ? 'در حال ثبت رزرو...' : 'تأیید زمان کلاس';
        }
    }

    function clearSlotSelection() {
        state.selectedStartTime = '';
        state.selectedStartTimeFa = '';
        state.selectedEndTimeFa = '';
        state.selectedRoomName = '';
        if (selectedStartHidden) selectedStartHidden.value = '';
        slotsContainer?.querySelectorAll('.sct-slot-btn.is-selected').forEach((btn) => {
            btn.classList.remove('is-selected');
            btn.setAttribute('aria-pressed', 'false');
        });
        syncSummaryAndSubmit();
    }

    function syncSummaryAndSubmit() {
        const hasSelection = Boolean(state.selectedDateIso && state.selectedStartTime);

        if (selectedDateHidden) selectedDateHidden.value = state.selectedDateIso;
        if (selectedStartHidden) selectedStartHidden.value = state.selectedStartTime;

        if (summaryCard) summaryCard.classList.toggle('has-selection', hasSelection);
        if (summaryEmpty) summaryEmpty.classList.toggle('is-hidden', hasSelection);
        if (summaryDetails) summaryDetails.classList.toggle('is-hidden', !hasSelection);

        if (hasSelection) {
            if (summaryDateEl) summaryDateEl.textContent = state.selectedDateLongFa || state.selectedDateIso;
            if (summaryTimeEl) {
                summaryTimeEl.textContent = state.selectedStartTimeFa && state.selectedEndTimeFa
                    ? `${state.selectedStartTimeFa} تا ${state.selectedEndTimeFa}`
                    : state.selectedStartTime;
            }
            if (summaryRoomRow && summaryRoomEl) {
                if (state.selectedRoomName) {
                    summaryRoomEl.textContent = state.selectedRoomName;
                    summaryRoomRow.classList.remove('is-hidden');
                } else {
                    summaryRoomRow.classList.add('is-hidden');
                }
            }
        }

        if (confirmBtn && !state.isSubmitting) {
            confirmBtn.disabled = !hasSelection;
        }
    }

    function syncMonthNavControls(cal) {
        state.year = cal.jalaliYear;
        state.month = cal.jalaliMonth;
        state.canGoPrev = Boolean(cal.canGoPrevMonth);
        state.canGoNext = Boolean(cal.canGoNextMonth);
        state.prevYear = cal.prevYear;
        state.prevMonth = cal.prevMonth;
        state.nextYear = cal.nextYear;
        state.nextMonth = cal.nextMonth;
        state.firstAvailableDateIso = cal.firstAvailableDateIso || '';

        if (prevMonthBtn) prevMonthBtn.disabled = !state.canGoPrev;
        if (nextMonthBtn) nextMonthBtn.disabled = !state.canGoNext;

        if (monthSelect) {
            monthSelect.value = `${cal.jalaliYear}-${cal.jalaliMonth}`;
        }

        if (firstAvailableBtn) {
            firstAvailableBtn.classList.toggle('is-hidden', !state.firstAvailableDateIso);
        }
    }

    function createDayButton(day) {
        const cell = document.createElement('div');
        cell.className = 'sct-day-cell';

        const btn = document.createElement('button');
        btn.type = 'button';
        btn.dataset.dateIso = day.gregorianDateIso;

        // Status enum: 0=OutOfMonth, 1=Past, 2=NoAvailability, 3=FullCapacity, 4=Available
        let statusClass = 'sct-day-btn--unavailable';
        let subText = '';

        if (!day.isCurrentMonth || day.status === 0) {
            btn.className = 'sct-day-btn sct-day-btn--out';
            btn.disabled = true;
            btn.tabIndex = -1;
            btn.setAttribute('aria-hidden', 'true');
            cell.appendChild(btn);
            return cell;
        }

        if (day.status === 1) {
            statusClass = 'sct-day-btn--past';
        } else if (day.status === 2) {
            statusClass = 'sct-day-btn--unavailable';
        } else if (day.status === 3) {
            statusClass = 'sct-day-btn--full';
            subText = 'تکمیل';
        } else if (day.status === 4) {
            statusClass = 'sct-day-btn--available';
            subText = `${toPersianDigits(day.availableSlotsCount)} آزاد`;
        }

        btn.className = `sct-day-btn ${statusClass}`;
        if (day.isToday) btn.classList.add('sct-day-btn--today');
        if (day.isSelected) btn.classList.add('is-selected');

        btn.disabled = !day.isSelectable;
        btn.setAttribute('aria-pressed', day.isSelected ? 'true' : 'false');

        let ariaLabel = `${day.dayOfWeekName} ${day.jalaliDateFa}`;
        if (day.status === 4) ariaLabel += ` — ${toPersianDigits(day.availableSlotsCount)} بازه آزاد`;
        else if (day.status === 3) ariaLabel += ' — تکمیل ظرفیت';
        else ariaLabel += ' — بدون زمان آزاد';
        btn.setAttribute('aria-label', ariaLabel);

        const numSpan = document.createElement('span');
        numSpan.className = 'sct-day-num';
        numSpan.textContent = day.jalaliDayFa;
        btn.appendChild(numSpan);

        if (subText) {
            const subSpan = document.createElement('span');
            subSpan.className = 'sct-day-sub';
            subSpan.textContent = subText;
            btn.appendChild(subSpan);
        }

        if (day.hasStudentBooking) {
            const dot = document.createElement('span');
            dot.className = 'sct-day-booking-dot';
            dot.title = 'شما در این روز رزرو دارید';
            btn.appendChild(dot);
        }

        cell.appendChild(btn);
        return cell;
    }

    function renderCalendarDays(days) {
        if (!calendarGrid) return;
        calendarGrid.innerHTML = '';
        const frag = document.createDocumentFragment();
        days.forEach((day) => frag.appendChild(createDayButton(day)));
        calendarGrid.appendChild(frag);
    }

    function renderDaySlots(dateIso, dateLongFa, slots, emptyMessage) {
        state.selectedDateIso = dateIso || '';
        state.selectedDateLongFa = dateLongFa || '';
        if (selectedDateHidden) selectedDateHidden.value = state.selectedDateIso;

        if (slotsDateBadge) {
            slotsDateBadge.textContent = dateLongFa || 'ابتدا یک روز را انتخاب کنید';
        }

        clearSlotSelection();

        if (!slotsContainer) return;
        slotsContainer.innerHTML = '';

        if (!slots || slots.length === 0) {
            const emptyDiv = document.createElement('div');
            emptyDiv.className = 'sct-slots-empty';
            emptyDiv.textContent = emptyMessage || 'برای این روز زمان آزادی در برنامه مدرس ثبت نشده است.';
            slotsContainer.appendChild(emptyDiv);
            return;
        }

        const grid = document.createElement('div');
        grid.className = 'sct-slots-grid';
        grid.setAttribute('role', 'group');
        grid.setAttribute('aria-label', 'بازه‌های ۲۰ دقیقه‌ای');

        slots.forEach((slot) => {
            const btn = document.createElement('button');
            btn.type = 'button';

            // SlotSelectionStatus: 1=Available, 2=BookedByOther, 3=SelectedByCurrentStudent, 4=StudentConflict
            let modifier = 'sct-slot-btn--booked';
            if (slot.status === 1) modifier = 'sct-slot-btn--available';
            else if (slot.status === 3) modifier = 'sct-slot-btn--yours';

            btn.className = `sct-slot-btn ${modifier}`;
            btn.disabled = !slot.isSelectable;
            btn.dataset.startTime = slot.startTime;
            btn.dataset.startTimeFa = slot.startTimeFa;
            btn.dataset.endTimeFa = slot.endTimeFa;
            btn.dataset.roomName = slot.roomName || '';
            btn.setAttribute('aria-pressed', 'false');

            const timeSpan = document.createElement('span');
            timeSpan.className = 'sct-slot-time';
            timeSpan.textContent = slot.timeRangeFa;

            const statusSpan = document.createElement('span');
            statusSpan.className = 'sct-slot-status';
            statusSpan.textContent = slot.statusLabel;

            btn.appendChild(timeSpan);
            btn.appendChild(statusSpan);
            grid.appendChild(btn);
        });

        slotsContainer.appendChild(grid);
    }

    async function loadMonth(year, month, preferredDateIso = null) {
        if (!calendarGrid) return;
        calendarGrid.classList.add('is-loading');

        try {
            const params = new URLSearchParams({
                year: String(year),
                month: String(month)
            });
            if (state.enrollmentId) params.set('enrollmentId', String(state.enrollmentId));
            if (preferredDateIso) params.set('selectedDate', preferredDateIso);

            const res = await fetch(`/Account/GetClassTimeCalendarMonth?${params.toString()}`, {
                headers: { 'Accept': 'application/json' }
            });
            const data = await res.json().catch(() => null);
            if (!res.ok || !data?.success) {
                showError(data?.message || 'خطا در بارگذاری تقویم شمسی. لطفاً دوباره تلاش کنید.');
                return;
            }

            syncMonthNavControls(data.calendar);
            renderCalendarDays(data.calendar.days || []);

            if (data.selectedDateIso) {
                renderDaySlots(data.selectedDateIso, data.selectedDateLongFa, data.slots || [], data.dayMessage);
            } else {
                renderDaySlots('', '', [], 'در این ماه زمان آزادی برای رزرو وجود ندارد. می‌توانید ماه‌های بعدی را بررسی کنید.');
            }
        } catch {
            showError('خطا در ارتباط با سرور هنگام بارگذاری تقویم.');
        } finally {
            calendarGrid.classList.remove('is-loading');
        }
    }

    async function loadDaySlots(dateIso) {
        if (!dateIso || !slotsContainer) return;

        // Highlight selected day immediately
        calendarGrid?.querySelectorAll('.sct-day-btn').forEach((btn) => {
            const isMatch = btn.dataset.dateIso === dateIso;
            btn.classList.toggle('is-selected', isMatch);
            btn.setAttribute('aria-pressed', isMatch ? 'true' : 'false');
        });

        clearSlotSelection();
        slotsContainer.innerHTML = '<div class="sct-slots-empty">در حال بارگذاری ساعت‌های آزاد...</div>';

        try {
            const params = new URLSearchParams({ date: dateIso });
            if (state.enrollmentId) params.set('enrollmentId', String(state.enrollmentId));

            const res = await fetch(`/Account/GetDayTimeSlots?${params.toString()}`, {
                headers: { 'Accept': 'application/json' }
            });
            const data = await res.json().catch(() => null);
            if (!res.ok || !data?.success) {
                showError(data?.message || 'امکان دریافت زمان‌های این روز وجود ندارد.');
                renderDaySlots(dateIso, '', [], data?.message || 'خطا در دریافت ساعت‌ها.');
                return;
            }

            renderDaySlots(data.dateIso, data.dateLongFa, data.slots || [], data.message);
        } catch {
            showError('خطای شبکه هنگام دریافت زمان‌های روز انتخاب‌شده.');
        }
    }

    function toPersianDigits(val) {
        const digits = ['۰', '۱', '۲', '۳', '۴', '۵', '۶', '۷', '۸', '۹'];
        return String(val ?? '').replace(/\d/g, (d) => digits[Number(d)]);
    }

    // Event Delegation: Calendar Day Click
    calendarGrid?.addEventListener('click', (e) => {
        const btn = e.target.closest('.sct-day-btn');
        if (!btn || btn.disabled || !btn.dataset.dateIso) return;
        showError('');
        loadDaySlots(btn.dataset.dateIso);
    });

    // Event Delegation: 20-Minute Slot Click
    slotsContainer?.addEventListener('click', (e) => {
        const btn = e.target.closest('.sct-slot-btn');
        if (!btn || btn.disabled) return;

        showError('');
        slotsContainer.querySelectorAll('.sct-slot-btn.is-selected').forEach((other) => {
            other.classList.remove('is-selected');
            other.setAttribute('aria-pressed', 'false');
        });

        btn.classList.add('is-selected');
        btn.setAttribute('aria-pressed', 'true');

        state.selectedStartTime = btn.dataset.startTime || '';
        state.selectedStartTimeFa = btn.dataset.startTimeFa || '';
        state.selectedEndTimeFa = btn.dataset.endTimeFa || '';
        state.selectedRoomName = btn.dataset.roomName || '';

        syncSummaryAndSubmit();
    });

    prevMonthBtn?.addEventListener('click', () => {
        if (!state.canGoPrev) return;
        showError('');
        loadMonth(state.prevYear, state.prevMonth);
    });

    nextMonthBtn?.addEventListener('click', () => {
        if (!state.canGoNext) return;
        showError('');
        loadMonth(state.nextYear, state.nextMonth);
    });

    monthSelect?.addEventListener('change', () => {
        const [y, m] = (monthSelect.value || '').split('-').map(Number);
        if (!y || !m) return;
        showError('');
        loadMonth(y, m);
    });

    firstAvailableBtn?.addEventListener('click', () => {
        if (!state.firstAvailableDateIso) return;
        showError('');
        loadDaySlots(state.firstAvailableDateIso);
    });

    enrollmentSelect?.addEventListener('change', () => {
        const nextId = enrollmentSelect.value;
        const url = new URL(window.location.href);
        url.searchParams.set('enrollmentId', nextId);
        url.searchParams.delete('date');
        window.location.href = url.toString();
    });

    // AJAX Form Booking Submission (preserving Skip button normal POST)
    form?.addEventListener('submit', async (e) => {
        const submitter = e.submitter;
        if (submitter && submitter.getAttribute('name') === 'actionType' && submitter.getAttribute('value') === 'skip') {
            return; // Allow normal MVC POST for skip
        }

        e.preventDefault();
        if (state.isSubmitting) return;

        if (!state.selectedDateIso || !state.selectedStartTime) {
            showError('لطفاً ابتدا یک روز و یک بازه ۲۰ دقیقه‌ای آزاد انتخاب کنید.');
            return;
        }

        showError('');
        setSubmitting(true);

        try {
            const res = await fetch('/Account/BookClassTime', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': getAntiForgery()
                },
                body: JSON.stringify({
                    enrollmentId: state.enrollmentId,
                    selectedDateIso: state.selectedDateIso,
                    selectedStartTime: state.selectedStartTime
                })
            });

            const data = await res.json().catch(() => null);
            if (!res.ok || !data?.success) {
                const errMsg = data?.message || 'امکان ثبت این زمان کلاس وجود ندارد. لطفاً زمان دیگری را انتخاب کنید.';
                showError(errMsg);

                // Refresh calendar & selected day's slots immediately after conflict or validation error
                const preservedDate = state.selectedDateIso;
                clearSlotSelection();
                await loadMonth(state.year, state.month, preservedDate);
                return;
            }

            showSuccess(data.message || 'زمان کلاس با موفقیت ثبت شد.');
            window.setTimeout(() => {
                window.location.href = data.redirectUrl || '/Student';
            }, 650);
        } catch {
            showError('خطای ارتباط با سرور رخ داد. لطفاً اتصال اینترنت خود را بررسی کرده و دوباره تلاش کنید.');
        } finally {
            setSubmitting(false);
        }
    });

    syncSummaryAndSubmit();
})();

