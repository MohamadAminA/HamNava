(() => {
    const D = window.HamNavaDashboard;

    // ---------------------------------------------------------
    // 1. Excused Absence Requests (/Requests/Absence)
    // ---------------------------------------------------------
    const absForm = document.getElementById('req-absence-form');
    if (absForm) {
        const radios = Array.from(document.querySelectorAll('.js-abs-session-radio'));
        const selectedBadge = document.getElementById('abs-selected-badge');
        const submitBtn = document.getElementById('abs-submit-btn');

        function getSelectedRadio() {
            return radios.find((rb) => rb.checked) || null;
        }

        function refreshAbsenceSelection() {
            radios.forEach((rb) => {
                rb.closest('.hn-req-session-card')?.classList.toggle('is-selected', rb.checked);
            });

            const selected = getSelectedRadio();
            if (submitBtn) submitBtn.disabled = !selected;

            if (selectedBadge) {
                if (selected) {
                    const card = selected.closest('.hn-req-session-card');
                    const weekday = card?.dataset.weekday || '';
                    const date = card?.dataset.date || '';
                    selectedBadge.textContent = `${weekday} ${date}`.trim() || '۱ جلسه انتخاب‌شده';
                    selectedBadge.className = 'hn-badge hn-badge--present';
                } else {
                    selectedBadge.textContent = 'جلسه‌ای انتخاب نشده';
                    selectedBadge.className = 'hn-badge hn-badge--pending';
                }
            }
        }

        function showAbsenceSuccessModal() {
            D.openModal('ثبت موفق درخواست غیبت', `
                <div style="display:flex; flex-direction:column; gap:14px;">
                    <p style="margin:0; font-weight:600; color:var(--hn-espresso);">
                        ثبت درخواست غیبت موجه شما با موفقیت انجام شد.
                    </p>
                    <p style="margin:0; font-size:0.92rem; line-height:1.8; color:var(--hn-text-muted);">
                        به ازای هر جلسه غیبت موجه، می‌توانید در روز دیگری در کلاس جبرانی شرکت کنید.
                    </p>
                    <div class="hn-actions-row" style="margin-top:6px;">
                        <a href="/Requests/Reschedule" class="hn-btn hn-btn-primary">انتخاب کلاس جبرانی</a>
                        <button type="button" id="abs-modal-close-btn" class="hn-btn hn-btn-outline">بستن</button>
                    </div>
                </div>
            `);

            const backdrop = document.getElementById('hn-modal-backdrop');
            let reloaded = false;
            const reloadPage = () => {
                if (reloaded) return;
                reloaded = true;
                location.reload();
            };

            document.getElementById('abs-modal-close-btn')?.addEventListener('click', () => {
                D.closeModal();
                reloadPage();
            });

            if (backdrop) {
                const observer = new MutationObserver(() => {
                    if (!backdrop.classList.contains('is-open')) {
                        observer.disconnect();
                        reloadPage();
                    }
                });
                observer.observe(backdrop, { attributes: true, attributeFilter: ['class'] });
            }
        }

        radios.forEach((rb) => rb.addEventListener('change', refreshAbsenceSelection));

        absForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            const selected = getSelectedRadio();
            if (!selected) {
                D.showToast('لطفاً یک جلسه را انتخاب کنید.', 'error');
                return;
            }

            if (submitBtn) submitBtn.disabled = true;
            try {
                const res = await D.postJson('/Requests/SubmitAbsence', {
                    sessionId: Number(selected.value),
                    reason: document.getElementById('abs-reason')?.value || ''
                });

                if (res.success) {
                    showAbsenceSuccessModal();
                } else {
                    D.showToast(res.message, 'error');
                    if (submitBtn) submitBtn.disabled = false;
                }
            } catch {
                D.showToast('خطا در ارتباط با سرور.', 'error');
                if (submitBtn) submitBtn.disabled = false;
            }
        });
    }

    // ---------------------------------------------------------
    // 2. Makeup Class Selection (/Requests/Reschedule)
    // ---------------------------------------------------------
    const reschedRoot = document.getElementById('resched-sct-root');
    if (reschedRoot) {
        const hasEnrollment = reschedRoot.dataset.hasEnrollment === 'true';
        const weekUrl = reschedRoot.dataset.weekUrl || '/Requests/GetRescheduleWeek';
        const postUrl = reschedRoot.dataset.postUrl || '/Requests/BookMakeup';
        const cancelUrl = reschedRoot.dataset.cancelUrl || '/Requests/CancelMakeup';
        const redirectUrl = reschedRoot.dataset.redirectUrl || '/Requests/Reschedule';

        const board = document.getElementById('resched-weekly-board');
        const form = document.getElementById('resched-sct-form');
        const prevWeekBtn = document.getElementById('resched-prev-week');
        const nextWeekBtn = document.getElementById('resched-next-week');
        const weekTitleEl = document.getElementById('resched-week-title');

        const previewBox = document.getElementById('sct-selection-preview');
        const previewText = document.getElementById('sct-selection-text');
        const confirmBtn = document.getElementById('sct-confirm-btn');
        const confirmLabel = confirmBtn?.querySelector('.auth-btn-label');
        const confirmSpinner = confirmBtn?.querySelector('.auth-spinner');

        const alertBox = document.getElementById('sct-alert-box');
        const alertText = document.getElementById('sct-alert-text');
        const successBox = document.getElementById('sct-success-box');
        const successText = document.getElementById('sct-success-text');

        const tokenInput = form?.querySelector('input[name="__RequestVerificationToken"]')
            || document.querySelector('input[name="__RequestVerificationToken"]');
        const getAntiForgery = () => (tokenInput ? tokenInput.value : '');

        let selectedSlot = null;
        let prevWeekJalali = '';
        let nextWeekJalali = '';
        let isSubmitting = false;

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

        function syncSelectionUi() {
            const hasSelection = Boolean(selectedSlot);
            if (previewBox && previewText) {
                if (hasSelection) {
                    previewText.textContent = `انتخاب شما: ${selectedSlot.dayOfWeekName} ${selectedSlot.jalaliDateFa} ${selectedSlot.timeRangeFa} — استاد ${selectedSlot.teacherName}`;
                    previewBox.classList.remove('is-hidden');
                } else {
                    previewText.textContent = '';
                    previewBox.classList.add('is-hidden');
                }
            }
            if (confirmBtn && !isSubmitting) {
                confirmBtn.disabled = !hasSelection;
            }
        }

        function setSubmitting(loading) {
            isSubmitting = loading;
            if (confirmBtn) {
                confirmBtn.disabled = loading || !selectedSlot;
            }
            if (confirmSpinner) confirmSpinner.classList.toggle('is-hidden', !loading);
            if (confirmLabel) confirmLabel.textContent = loading ? 'در حال ثبت...' : 'تأیید کلاس جبرانی';
        }

        function renderWeekBoard(data) {
            if (!board) return;
            selectedSlot = null;
            syncSelectionUi();

            if (weekTitleEl) weekTitleEl.textContent = data.weekTitle || '';
            prevWeekJalali = data.prevWeekJalali || '';
            nextWeekJalali = data.nextWeekJalali || '';
            if (prevWeekBtn) prevWeekBtn.disabled = !data.canGoPrevWeek;

            board.innerHTML = '';

            if (!data.days || data.days.length === 0) {
                const empty = document.createElement('div');
                empty.className = 'sct-day-col-empty';
                empty.style.gridColumn = '1/-1';
                empty.textContent = '—';
                board.appendChild(empty);
                return;
            }

            data.days.forEach((day) => {
                const col = document.createElement('section');
                col.className = `sct-day-col${day.isPastOrToday ? ' sct-day-col--disabled' : ''}`;

                const head = document.createElement('header');
                head.className = 'sct-day-col-head';

                const dayNameSpan = document.createElement('span');
                dayNameSpan.textContent = day.dayOfWeekName;
                head.appendChild(dayNameSpan);

                const dayDateSpan = document.createElement('span');
                dayDateSpan.className = 'sct-day-col-date';
                dayDateSpan.textContent = day.jalaliDateFa;
                head.appendChild(dayDateSpan);

                col.appendChild(head);

                const body = document.createElement('div');
                body.className = 'sct-day-col-body';

                if (!day.isSelectable || !day.slots || day.slots.length === 0) {
                    const empty = document.createElement('div');
                    empty.className = 'sct-day-col-empty';
                    empty.textContent = '—';
                    body.appendChild(empty);
                } else {
                    const firstSlot = day.slots[0];
                    const block = document.createElement('div');
                    block.className = 'sct-teacher-block';

                    const blockHead = document.createElement('div');
                    blockHead.className = 'sct-teacher-block-head';

                    const teacherNameEl = document.createElement('span');
                    teacherNameEl.className = 'sct-teacher-block-name';
                    teacherNameEl.textContent = `استاد ${firstSlot.teacherName}`;
                    blockHead.appendChild(teacherNameEl);
                    block.appendChild(blockHead);

                    const slotsWrap = document.createElement('div');
                    slotsWrap.className = 'sct-teacher-slots';

                    day.slots.forEach((slot) => {
                        const btn = document.createElement('button');
                        btn.type = 'button';
                        btn.className = 'sct-weekly-slot-btn';
                        btn.setAttribute('aria-pressed', 'false');
                        btn.textContent = slot.timeRangeFa || `${slot.startTimeFa} تا ${slot.actualClassEndFa}`;
                        btn.addEventListener('click', () => {
                            if (isSubmitting) return;
                            showError('');
                            board.querySelectorAll('.sct-weekly-slot-btn.is-selected').forEach((other) => {
                                other.classList.remove('is-selected');
                                other.setAttribute('aria-pressed', 'false');
                            });
                            btn.classList.add('is-selected');
                            btn.setAttribute('aria-pressed', 'true');
                            selectedSlot = slot;
                            syncSelectionUi();
                        });
                        slotsWrap.appendChild(btn);
                    });

                    block.appendChild(slotsWrap);
                    body.appendChild(block);
                }

                col.appendChild(body);
                board.appendChild(col);
            });
        }

        async function loadWeek(jalaliDate) {
            if (!hasEnrollment || !board) return;
            showError('');
            selectedSlot = null;
            syncSelectionUi();

            const query = jalaliDate ? `?jalaliDate=${encodeURIComponent(jalaliDate)}` : '';

            try {
                const res = await fetch(`${weekUrl}${query}`);
                const data = await res.json().catch(() => null);
                if (!res.ok || !data?.success) {
                    showError(data?.message || 'خطا در بارگذاری برنامه هفتگی.');
                    return;
                }
                renderWeekBoard(data);
            } catch {
                showError('خطا در ارتباط با سرور. لطفاً دوباره تلاش کنید.');
            }
        }

        prevWeekBtn?.addEventListener('click', () => {
            if (prevWeekBtn.disabled || !prevWeekJalali || isSubmitting) return;
            loadWeek(prevWeekJalali);
        });

        nextWeekBtn?.addEventListener('click', () => {
            if (!nextWeekJalali || isSubmitting) return;
            loadWeek(nextWeekJalali);
        });

        form?.addEventListener('submit', async (e) => {
            e.preventDefault();
            if (isSubmitting) return;

            if (!selectedSlot) {
                showError('لطفاً ابتدا یک زمان آزاد را انتخاب کنید.');
                return;
            }

            showError('');
            setSubmitting(true);

            try {
                const res = await fetch(postUrl, {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': getAntiForgery()
                    },
                    body: JSON.stringify({
                        proposedJalaliDate: selectedSlot.jalaliDate,
                        proposedStartTime: selectedSlot.startTime,
                        proposedRoomId: selectedSlot.roomId || null
                    })
                });

                const data = await res.json().catch(() => null);
                if (!res.ok || !data?.success) {
                    showError(data?.message || 'امکان ثبت این زمان وجود ندارد. لطفاً زمان دیگری را انتخاب کنید.');
                    return;
                }

                showSuccess(data.message || 'کلاس جبرانی با موفقیت ثبت شد.');
                window.setTimeout(() => {
                    window.location.href = redirectUrl;
                }, 550);
            } catch {
                showError('خطا در ارتباط با سرور. لطفاً دوباره تلاش کنید.');
            } finally {
                setSubmitting(false);
            }
        });

        document.querySelectorAll('.js-makeup-cancel').forEach((btn) => {
            btn.addEventListener('click', async () => {
                const id = Number(btn.dataset.sessionId);
                if (!id) return;
                btn.disabled = true;
                try {
                    const res = await fetch(cancelUrl, {
                        method: 'POST',
                        headers: {
                            'Content-Type': 'application/json',
                            'RequestVerificationToken': getAntiForgery()
                        },
                        body: JSON.stringify({ sessionId: id })
                    });
                    const data = await res.json().catch(() => null);
                    if (res.ok && data?.success) {
                        D.showToast(data.message || 'کلاس جبرانی لغو شد.', 'success');
                        setTimeout(() => window.location.href = redirectUrl, 550);
                    } else {
                        D.showToast(data?.message || 'امکان لغو این جلسه وجود ندارد.', 'error');
                        btn.disabled = false;
                    }
                } catch {
                    D.showToast('خطا در ارتباط با سرور.', 'error');
                    btn.disabled = false;
                }
            });
        });

        if (hasEnrollment) {
            loadWeek('');
        }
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
