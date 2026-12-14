(() => {
    const root = document.getElementById('sct-root');
    if (!root) return;

    const form = document.getElementById('select-class-time-form');
    const board = document.getElementById('sct-weekly-board');
    const teacherFilter = document.getElementById('sct-teacher-filter');

    const teacherHidden = document.getElementById('sct-selected-teacher-id');
    const dayHidden = document.getElementById('sct-selected-day-of-week');
    const startHidden = document.getElementById('sct-selected-start-time');
    const roomHidden = document.getElementById('sct-selected-room-id');

    const previewBox = document.getElementById('sct-selection-preview');
    const previewText = document.getElementById('sct-selection-text');

    const confirmBtn = document.getElementById('sct-confirm-btn');
    const confirmLabel = confirmBtn?.querySelector('.auth-btn-label');
    const confirmSpinner = confirmBtn?.querySelector('.auth-spinner');

    const alertBox = document.getElementById('sct-alert-box');
    const alertText = document.getElementById('sct-alert-text');
    const successBox = document.getElementById('sct-success-box');
    const successText = document.getElementById('sct-success-text');

    const tokenInput = form?.querySelector('input[name="__RequestVerificationToken"]');
    const getAntiForgery = () => (tokenInput ? tokenInput.value : '');
    const postUrl = root.dataset.postUrl || '/Account/BookOnboardingClassTime';
    const configuredRedirectUrl = root.dataset.redirectUrl || '';

    const state = {
        teacherId: null,
        dayOfWeek: null,
        startTime: '',
        roomId: null,
        teacherName: '',
        dayName: '',
        timeRange: '',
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

    function syncUi() {
        const hasSelection = Boolean(state.teacherId && state.dayOfWeek !== null && state.startTime);

        if (teacherHidden) teacherHidden.value = state.teacherId ? String(state.teacherId) : '';
        if (dayHidden) dayHidden.value = state.dayOfWeek !== null ? String(state.dayOfWeek) : '';
        if (startHidden) startHidden.value = state.startTime || '';
        if (roomHidden) roomHidden.value = state.roomId ? String(state.roomId) : '';

        if (previewBox && previewText) {
            if (hasSelection) {
                previewText.textContent = `انتخاب شما: ${state.dayName} ${state.timeRange} — استاد ${state.teacherName}`;
                previewBox.classList.remove('is-hidden');
            } else {
                previewText.textContent = '';
                previewBox.classList.add('is-hidden');
            }
        }

        if (confirmBtn && !state.isSubmitting) {
            confirmBtn.disabled = !hasSelection;
        }
    }

    function clearSelection() {
        state.teacherId = null;
        state.dayOfWeek = null;
        state.startTime = '';
        state.roomId = null;
        state.teacherName = '';
        state.dayName = '';
        state.timeRange = '';
        board?.querySelectorAll('.sct-weekly-slot-btn.is-selected').forEach((btn) => {
            btn.classList.remove('is-selected');
            btn.setAttribute('aria-pressed', 'false');
        });
        syncUi();
    }

    function setSubmitting(loading) {
        state.isSubmitting = loading;
        if (confirmBtn) {
            confirmBtn.disabled = loading || !state.teacherId || state.dayOfWeek === null || !state.startTime;
        }
        if (confirmSpinner) confirmSpinner.classList.toggle('is-hidden', !loading);
        if (confirmLabel) confirmLabel.textContent = loading ? 'در حال ثبت...' : 'تأیید زمان کلاس';
    }

    board?.addEventListener('click', (e) => {
        const btn = e.target.closest('.sct-weekly-slot-btn');
        if (!btn || btn.disabled || state.isSubmitting) return;

        showError('');
        board.querySelectorAll('.sct-weekly-slot-btn.is-selected').forEach((other) => {
            other.classList.remove('is-selected');
            other.setAttribute('aria-pressed', 'false');
        });

        btn.classList.add('is-selected');
        btn.setAttribute('aria-pressed', 'true');

        state.teacherId = Number(btn.dataset.teacherId);
        state.dayOfWeek = Number(btn.dataset.day);
        state.startTime = btn.dataset.startTime || '';
        state.roomId = btn.dataset.roomId ? Number(btn.dataset.roomId) : null;
        state.teacherName = btn.dataset.teacherName || '';
        state.dayName = btn.dataset.dayName || '';
        state.timeRange = btn.dataset.timeRange || '';

        syncUi();
    });

    teacherFilter?.addEventListener('change', () => {
        const targetTeacher = teacherFilter.value;
        board?.querySelectorAll('.sct-day-col').forEach((col) => {
            let visibleBlocks = 0;
            col.querySelectorAll('.sct-teacher-block').forEach((block) => {
                const match = !targetTeacher || block.dataset.teacherId === targetTeacher;
                block.classList.toggle('is-hidden', !match);
                if (match) visibleBlocks++;
            });
            col.classList.toggle('is-hidden', visibleBlocks === 0);
        });

        if (targetTeacher && state.teacherId && String(state.teacherId) !== targetTeacher) {
            clearSelection();
        }
    });

    form?.addEventListener('submit', async (e) => {
        const submitter = e.submitter;
        if (submitter && submitter.getAttribute('name') === 'actionType' && submitter.getAttribute('value') === 'skip') {
            return;
        }

        e.preventDefault();
        if (state.isSubmitting) return;

        if (!state.teacherId || state.dayOfWeek === null || !state.startTime) {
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
                    teacherId: state.teacherId,
                    dayOfWeek: state.dayOfWeek,
                    startTime: state.startTime,
                    roomId: state.roomId
                })
            });

            const data = await res.json().catch(() => null);
            if (!res.ok || !data?.success) {
                showError(data?.message || 'امکان ثبت این زمان وجود ندارد. لطفاً زمان دیگری را انتخاب کنید.');
                return;
            }

            showSuccess(data.message || 'زمان کلاس با موفقیت ثبت شد.');
            window.setTimeout(() => {
                window.location.href = configuredRedirectUrl || data.redirectUrl || '/Student';
            }, 550);
        } catch {
            showError('خطا در ارتباط با سرور. لطفاً دوباره تلاش کنید.');
        } finally {
            setSubmitting(false);
        }
    });

    syncUi();
})();
