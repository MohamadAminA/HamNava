(() => {
    const step1El = document.getElementById('step-phone');
    const step2El = document.getElementById('step-otp');
    const pill1 = document.getElementById('pill-step-1');
    const pill2 = document.getElementById('pill-step-2');
    const pill3 = document.getElementById('pill-step-3');

    const phoneForm = document.getElementById('phone-form');
    const phoneInput = document.getElementById('phone-input');
    const phoneError = document.getElementById('phone-error');
    const phoneBtn = document.getElementById('phone-submit-btn');

    const otpForm = document.getElementById('otp-form');
    const otpBoxes = Array.from(document.querySelectorAll('.otp-box'));
    const otpError = document.getElementById('otp-error');
    const otpBtn = document.getElementById('otp-submit-btn');
    const targetPhoneLabel = document.getElementById('otp-target-phone');
    const editPhoneBtn = document.getElementById('edit-phone-btn');
    const resendBtn = document.getElementById('resend-otp-btn');
    const countdownLabel = document.getElementById('resend-countdown');

    const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
    const getAntiForgery = () => tokenInput ? tokenInput.value : '';

    let currentPhone = '';
    let countdownTimer = null;
    let isSubmitting = false;

    function toEnglishDigits(str) {
        return (str || '').replace(/[\u06F0-\u06F9]/g, (d) => String(d.charCodeAt(0) - 0x06F0))
            .replace(/[\u0660-\u0669]/g, (d) => String(d.charCodeAt(0) - 0x0660));
    }

    function normalizeIranianPhone(raw) {
        let digits = toEnglishDigits(raw).replace(/\D/g, '');
        if (digits.startsWith('0098') && digits.length === 14) digits = '0' + digits.slice(4);
        else if (digits.startsWith('98') && digits.length === 12) digits = '0' + digits.slice(2);
        else if (digits.startsWith('9') && digits.length === 10) digits = '0' + digits;
        return digits;
    }

    function setLoading(btn, loading) {
        if (!btn) return;
        btn.disabled = loading;
        const spinner = btn.querySelector('.auth-spinner');
        if (spinner) spinner.classList.toggle('is-hidden', !loading);
    }

    function startCountdown(seconds) {
        clearInterval(countdownTimer);
        let remaining = Math.max(0, Number(seconds) || 0);
        if (resendBtn) resendBtn.disabled = remaining > 0;

        const render = () => {
            if (!countdownLabel) return;
            if (remaining <= 0) {
                countdownLabel.textContent = '';
                if (resendBtn) resendBtn.disabled = false;
                clearInterval(countdownTimer);
                return;
            }
            const m = Math.floor(remaining / 60);
            const s = String(remaining % 60).padStart(2, '0');
            countdownLabel.textContent = `ارسال مجدد تا ${m}:${s}`;
            remaining--;
        };

        render();
        if (remaining > 0) {
            countdownTimer = setInterval(render, 1000);
        }
    }

    if (phoneInput) {
        phoneInput.addEventListener('input', () => {
            const converted = toEnglishDigits(phoneInput.value).replace(/[^\d+]/g, '');
            if (phoneInput.value !== converted) phoneInput.value = converted;
            if (phoneError) phoneError.textContent = '';
        });
    }

    async function submitOtpRequest(phone, isResend = false) {
        if (isSubmitting) return;
        const normalized = normalizeIranianPhone(phone);
        if (!/^09\d{9}$/.test(normalized)) {
            if (phoneError) phoneError.textContent = 'لطفاً یک شماره موبایل معتبر ایرانی (مانند 09123456789) وارد کنید.';
            return;
        }

        isSubmitting = true;
        setLoading(isResend ? resendBtn : phoneBtn, true);

        try {
            const res = await fetch('/Account/RequestOtp', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': getAntiForgery()
                },
                body: JSON.stringify({ phoneNumber: normalized })
            });

            const data = await res.json().catch(() => null);
            if (!res.ok || !data?.success) {
                const msg = data?.message || 'خطا در برقراری ارتباط با سرور. لطفاً دوباره تلاش کنید.';
                if (isResend && otpError) otpError.textContent = msg;
                else if (phoneError) phoneError.textContent = msg;

                if (data?.cooldownSeconds > 0) {
                    startCountdown(data.cooldownSeconds);
                }
                return;
            }

            currentPhone = data.phoneNumber;
            if (targetPhoneLabel) targetPhoneLabel.textContent = currentPhone;
            step1El?.classList.add('is-hidden');
            step2El?.classList.remove('is-hidden');
            pill1?.classList.remove('is-active');
            pill1?.classList.add('is-done');
            pill2?.classList.add('is-active');

            if (otpError) otpError.textContent = '';
            otpBoxes.forEach((b) => { b.value = ''; });
            otpBoxes[0]?.focus();
            startCountdown(data.cooldownSeconds);
        } catch {
            if (phoneError) phoneError.textContent = 'خطای شبکه رخ داد. لطفاً اتصال اینترنت خود را بررسی کنید.';
        } finally {
            isSubmitting = false;
            setLoading(isResend ? resendBtn : phoneBtn, false);
        }
    }

    if (phoneForm) {
        phoneForm.addEventListener('submit', (e) => {
            e.preventDefault();
            submitOtpRequest(phoneInput?.value || '', false);
        });
    }

    if (resendBtn) {
        resendBtn.addEventListener('click', () => {
            if (!resendBtn.disabled && currentPhone) {
                submitOtpRequest(currentPhone, true);
            }
        });
    }

    if (editPhoneBtn) {
        editPhoneBtn.addEventListener('click', () => {
            clearInterval(countdownTimer);
            step2El?.classList.add('is-hidden');
            step1El?.classList.remove('is-hidden');
            pill2?.classList.remove('is-active');
            pill1?.classList.remove('is-done');
            pill1?.classList.add('is-active');
            if (otpError) otpError.textContent = '';
            phoneInput?.focus();
        });
    }

    otpBoxes.forEach((box, idx) => {
            box.addEventListener('input', () => {
                const clean = toEnglishDigits(box.value).replace(/\D/g, '');
                box.value = clean.slice(-1);
                if (otpError) otpError.textContent = '';
                if (box.value && idx < otpBoxes.length - 1) {
                    otpBoxes[idx + 1].focus();
                }
                if (otpBoxes.every((b) => b.value.length === 1)) {
                    otpForm?.requestSubmit();
                }
            });

            box.addEventListener('keydown', (e) => {
                if (e.key === 'Backspace' && !box.value && idx > 0) {
                    otpBoxes[idx - 1].focus();
                }
            });

            box.addEventListener('paste', (e) => {
                e.preventDefault();
                const pasted = toEnglishDigits(e.clipboardData?.getData('text') || '').replace(/\D/g, '').slice(0, 4);
                if (!pasted) return;
                pasted.split('').forEach((ch, i) => {
                    if (otpBoxes[i]) otpBoxes[i].value = ch;
                });
                const nextIdx = Math.min(pasted.length, otpBoxes.length - 1);
                otpBoxes[nextIdx]?.focus();
                if (pasted.length === 4) {
                    otpForm?.requestSubmit();
                }
            });
        });

        if (otpForm) {
            otpForm.addEventListener('submit', async (e) => {
                e.preventDefault();
                if (isSubmitting) return;

                const code = otpBoxes.map((b) => toEnglishDigits(b.value)).join('');
                if (code.length !== 4) {
                    if (otpError) otpError.textContent = 'لطفاً هر ۴ رقم کد تأیید را وارد کنید.';
                    return;
                }

                isSubmitting = true;
                setLoading(otpBtn, true);

                try {
                    const res = await fetch('/Account/VerifyOtp', {
                        method: 'POST',
                        headers: {
                            'Content-Type': 'application/json',
                            'RequestVerificationToken': getAntiForgery()
                        },
                        body: JSON.stringify({ phoneNumber: currentPhone, code })
                    });

                    const data = await res.json().catch(() => null);
                    if (!res.ok || !data?.success) {
                        if (otpError) otpError.textContent = data?.message || 'خطا در بررسی کد تأیید.';
                        return;
                    }

                    pill2?.classList.remove('is-active');
                    pill2?.classList.add('is-done');
                    if (data.needsRegistration) pill3?.classList.add('is-active');
                    window.location.href = data.redirectUrl || '/';
                } catch {
                    if (otpError) otpError.textContent = 'خطای شبکه رخ داد. لطفاً دوباره تلاش کنید.';
                } finally {
                    isSubmitting = false;
                    setLoading(otpBtn, false);
                }
            });
        }
    })();
