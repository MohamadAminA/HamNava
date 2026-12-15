(() => {
    const step1El = document.getElementById('step-phone');
    const step2El = document.getElementById('step-otp');

    const phoneForm = document.getElementById('phone-form');
    const phoneInput = document.getElementById('phone-input');
    const phoneWrap = document.getElementById('phone-input-wrap');
    const phoneError = document.getElementById('phone-error');
    const phoneBtn = document.getElementById('phone-submit-btn');

    const otpForm = document.getElementById('otp-form');
    const otpBoxesContainer = document.querySelector('.otp-boxes');
    const otpBoxes = Array.from(document.querySelectorAll('.otp-box'));
    const otpError = document.getElementById('otp-error');
    const otpBtn = document.getElementById('otp-submit-btn');
    const targetChannelLabel = document.getElementById('otp-target-channel-label');
    const targetPhoneLabel = document.getElementById('otp-target-phone');
    const editPhoneBtn = document.getElementById('edit-phone-btn');
    const resendBtn = document.getElementById('resend-otp-btn');
    const resendBtnLabel = document.getElementById('resend-btn-label');

    const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
    const getAntiForgery = () => (tokenInput ? tokenInput.value : '');
    const loginPageEl = document.querySelector('.login-page');
    const returnUrl = loginPageEl?.dataset?.returnUrl || new URLSearchParams(window.location.search).get('returnUrl') || null;
    const smsEnabled = loginPageEl?.dataset?.smsEnabled !== 'false';
    const emailEnabled = loginPageEl?.dataset?.emailEnabled !== 'false';
    const otpRequired = loginPageEl?.dataset?.otpRequired !== 'false';
    const smsOnly = smsEnabled && !emailEnabled;
    const emailOnly = !smsEnabled && emailEnabled;
    const bothChannelsDisabled = !smsEnabled && !emailEnabled;

    const PERSIAN_DIGITS = ['۰', '۱', '۲', '۳', '۴', '۵', '۶', '۷', '۸', '۹'];

    let currentIdentifier = '';
    let currentChannel = 'sms';
    let countdownTimer = null;
    let isCooldownActive = false;
    let isSubmitting = false;
    let otpSendCount = 0;
    let webOtpAbortController = null;

    function toEnglishDigits(str) {
        return (str || '')
            .replace(/[\u06F0-\u06F9]/g, (d) => String(d.charCodeAt(0) - 0x06F0))
            .replace(/[\u0660-\u0669]/g, (d) => String(d.charCodeAt(0) - 0x0660));
    }

    function toPersianDigits(str) {
        return toEnglishDigits(String(str ?? '')).replace(/\d/g, (d) => PERSIAN_DIGITS[Number(d)]);
    }

    function sanitizePhoneDisplay(raw) {
        const eng = toEnglishDigits(raw);
        const hasPlus = eng.trimStart().startsWith('+');
        const digits = eng.replace(/\D/g, '').slice(0, 14);
        const combined = (hasPlus ? '+' : '') + digits;
        return toPersianDigits(combined);
    }

    function normalizeIranianPhone(raw) {
        let digits = toEnglishDigits(raw).replace(/\D/g, '');
        if (digits.startsWith('0098') && digits.length === 14) digits = '0' + digits.slice(4);
        else if (digits.startsWith('98') && digits.length === 12) digits = '0' + digits.slice(2);
        else if (digits.startsWith('9') && digits.length === 10) digits = '0' + digits;
        return digits;
    }

    function isValidEmail(raw) {
        const trimmed = (raw || '').trim();
        return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(trimmed) && trimmed.length <= 200;
    }

    function setPhoneError(message) {
        if (phoneError) phoneError.textContent = message || '';
        const hasErr = Boolean(message);
        phoneWrap?.classList.toggle('has-error', hasErr);
        phoneInput?.setAttribute('aria-invalid', hasErr ? 'true' : 'false');
    }

    function setOtpError(message) {
        if (otpError) otpError.textContent = message || '';
        otpBoxesContainer?.classList.remove('is-error');
        if (message && otpBoxesContainer) {
            void otpBoxesContainer.offsetWidth;
            otpBoxesContainer.classList.add('is-error');
        }
    }

    function setLoading(btn, loading) {
        if (!btn) return;
        if (loading) {
            btn.disabled = true;
        } else if (btn !== resendBtn || !isCooldownActive) {
            btn.disabled = false;
        }
        const spinner = btn.querySelector('.auth-spinner');
        if (spinner) spinner.classList.toggle('is-hidden', !loading);
    }

    function syncPhoneInputState() {
        if (!phoneInput) return;
        const hasValue = phoneInput.value.length > 0;
        phoneInput.classList.toggle('has-value', hasValue);
        phoneInput.setAttribute('dir', hasValue ? 'ltr' : 'rtl');
    }

    function setCooldownActionsDisabled(disabled) {
        isCooldownActive = disabled;
        if (resendBtn) resendBtn.disabled = disabled;
        if (editPhoneBtn) editPhoneBtn.disabled = disabled;
    }

    function startCountdown(seconds) {
        clearInterval(countdownTimer);
        let remaining = Math.max(0, Number(seconds) || 0);
        setCooldownActionsDisabled(remaining > 0);

        const render = () => {
            if (!resendBtnLabel) return;
            if (remaining <= 0) {
                resendBtnLabel.textContent = 'ارسال مجدد کد';
                setCooldownActionsDisabled(false);
                clearInterval(countdownTimer);
                return;
            }
            const m = Math.floor(remaining / 60);
            const s = String(remaining % 60).padStart(2, '0');
            resendBtnLabel.textContent = `ارسال مجدد تا ${toPersianDigits(`${m}:${s}`)}`;
            remaining--;
        };

        render();
        if (remaining > 0) {
            countdownTimer = setInterval(render, 1000);
        }
    }

    function abortWebOtp() {
        if (webOtpAbortController) {
            webOtpAbortController.abort();
            webOtpAbortController = null;
        }
    }

    function startSmsOtpAutoFill() {
        abortWebOtp();
        if (currentChannel !== 'sms') return;
        if (!('OTPCredential' in window) || !navigator.credentials?.get) return;

        webOtpAbortController = new AbortController();
        navigator.credentials.get({
            otp: { transport: ['sms'] },
            signal: webOtpAbortController.signal
        }).then((otp) => {
            if (otp?.code) {
                fillOtpFromString(otp.code);
            }
        }).catch(() => {
            // Ignore abort / unsupported / timeout errors
        });
    }

    function getEmailLaunchTarget(email) {
        const domain = (email.split('@')[1] || '').toLowerCase().trim();
        if (domain === 'gmail.com' || domain === 'googlemail.com') {
            return { href: 'https://mail.google.com/', external: true, title: 'باز کردن Gmail' };
        }
        if (domain === 'outlook.com' || domain === 'hotmail.com' || domain === 'live.com' || domain === 'msn.com') {
            return { href: 'https://outlook.live.com/mail/', external: true, title: 'باز کردن Outlook' };
        }
        if (domain === 'yahoo.com' || domain === 'ymail.com' || domain === 'rocketmail.com') {
            return { href: 'https://mail.yahoo.com/', external: true, title: 'باز کردن Yahoo Mail' };
        }
        if (domain === 'icloud.com' || domain === 'me.com' || domain === 'mac.com') {
            return { href: 'https://www.icloud.com/mail/', external: true, title: 'باز کردن iCloud Mail' };
        }
        if (domain === 'proton.me' || domain === 'protonmail.com' || domain === 'pm.me') {
            return { href: 'https://mail.proton.me/', external: true, title: 'باز کردن Proton Mail' };
        }
        return { href: `mailto:${email}`, external: false, title: 'باز کردن برنامه ایمیل' };
    }

    function renderTargetIdentifier(target, channel) {
        if (!targetPhoneLabel) return;
        targetPhoneLabel.textContent = '';

        if (channel === 'email') {
            const launch = getEmailLaunchTarget(target);
            const link = document.createElement('a');
            link.href = launch.href;
            link.className = 'auth-otp-email-link';
            link.title = launch.title;
            link.textContent = target;
            if (launch.external) {
                link.target = '_blank';
                link.rel = 'noopener noreferrer';
            }
            targetPhoneLabel.appendChild(link);
        } else {
            targetPhoneLabel.textContent = toPersianDigits(target);
        }
    }

    function showOtpStep() {
        step1El?.classList.add('is-hidden');
        step2El?.classList.remove('is-hidden');
        setOtpError('');
        otpBoxes.forEach((box) => {
            box.value = '';
        });
        startSmsOtpAutoFill();
        requestAnimationFrame(() => {
            otpBoxes[0]?.focus();
        });
    }

    function showPhoneStep() {
        clearInterval(countdownTimer);
        abortWebOtp();
        isCooldownActive = false;
        step2El?.classList.add('is-hidden');
        step1El?.classList.remove('is-hidden');
        setOtpError('');
        requestAnimationFrame(() => {
            phoneInput?.focus();
        });
    }

    if (phoneInput) {
        const handlePhoneInputUpdate = () => {
            if (smsOnly) {
                const prevStart = phoneInput.selectionStart ?? phoneInput.value.length;
                const formatted = sanitizePhoneDisplay(phoneInput.value);
                if (phoneInput.value !== formatted) {
                    const delta = formatted.length - phoneInput.value.length;
                    phoneInput.value = formatted;
                    const nextPos = Math.max(0, prevStart + delta);
                    try {
                        phoneInput.setSelectionRange(nextPos, nextPos);
                    } catch {
                        // Ignore selection range errors on unsupported input types
                    }
                }
            }
            syncPhoneInputState();
            setPhoneError('');
        };

        phoneInput.addEventListener('input', handlePhoneInputUpdate);
        phoneInput.addEventListener('change', handlePhoneInputUpdate);

        syncPhoneInputState();
    }

    function resolveIdentifierForSubmit(rawValue) {
        const raw = (rawValue || '').trim();
        if (!raw) {
            const msg = smsOnly
                ? 'لطفاً شماره موبایل خود را وارد کنید.'
                : emailOnly
                    ? 'لطفاً ایمیل خود را وارد کنید.'
                    : 'لطفاً شماره موبایل یا ایمیل خود را وارد کنید.';
            return { valid: false, message: msg };
        }

        const looksLikeEmail = emailOnly || (!smsOnly && raw.includes('@'));
        if (looksLikeEmail) {
            if (!bothChannelsDisabled && !emailEnabled) {
                return { valid: false, message: 'ورود با ایمیل در حال حاضر غیرفعال است. لطفاً شماره موبایل خود را وارد کنید.' };
            }
            const normalizedEmail = raw.toLowerCase();
            if (!isValidEmail(normalizedEmail)) {
                return { valid: false, message: 'لطفاً یک ایمیل معتبر (مانند name@example.com) وارد کنید.' };
            }
            return { valid: true, identifier: normalizedEmail, channel: 'email' };
        }

        if (!bothChannelsDisabled && !smsEnabled) {
            return { valid: false, message: 'ورود با شماره موبایل در حال حاضر غیرفعال است. لطفاً ایمیل خود را وارد کنید.' };
        }

        const normalizedPhone = normalizeIranianPhone(raw);
        if (!/^09\d{9}$/.test(normalizedPhone)) {
            const msg = smsOnly
                ? 'لطفاً یک شماره موبایل معتبر ایرانی (مانند ۰۹۱۲۳۴۵۶۷۸۹) وارد کنید.'
                : 'لطفاً یک شماره موبایل معتبر ایرانی یا ایمیل صحیح وارد کنید.';
            return { valid: false, message: msg };
        }

        return { valid: true, identifier: normalizedPhone, channel: 'sms' };
    }

    async function submitOtpRequest(rawValue, isResend = false) {
        if (isSubmitting) return;

        const resolved = resolveIdentifierForSubmit(rawValue);
        if (!resolved.valid) {
            setPhoneError(resolved.message);
            phoneInput?.focus();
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
                body: JSON.stringify({ identifier: resolved.identifier, returnUrl })
            });

            const data = await res.json().catch(() => null);
            if (!res.ok || !data?.success) {
                const msg = toPersianDigits(data?.message || 'خطا در برقراری ارتباط با سرور. لطفاً دوباره تلاش کنید.');
                if (isResend) {
                    setOtpError(msg);
                } else {
                    setPhoneError(msg);
                }

                if (isResend && data?.cooldownSeconds > 0) {
                    startCountdown(data.cooldownSeconds);
                }
                return;
            }

            if (data.requiresOtp === false && data.redirectUrl) {
                window.location.href = data.redirectUrl;
                return;
            }

            otpSendCount += 1;
            const effectiveCooldown = otpSendCount >= 2
                ? Math.max(Number(data.cooldownSeconds) || 0, 120)
                : Math.max(Number(data.cooldownSeconds) || 0, 30);

            currentIdentifier = data.target;
            currentChannel = data.channel || resolved.channel;

            if (targetChannelLabel) {
                targetChannelLabel.textContent = currentChannel === 'email' ? 'ایمیل' : 'شماره';
            }
            if (editPhoneBtn) {
                editPhoneBtn.textContent = currentChannel === 'email' ? 'ویرایش ایمیل' : 'ویرایش شماره موبایل';
            }
            renderTargetIdentifier(currentIdentifier, currentChannel);

            if (!isResend) {
                showOtpStep();
            } else {
                setOtpError('');
                otpBoxes.forEach((box) => {
                    box.value = '';
                });
                startSmsOtpAutoFill();
                otpBoxes[0]?.focus();
            }

            startCountdown(effectiveCooldown);
        } catch {
            const netErr = 'خطای شبکه رخ داد. لطفاً اتصال اینترنت خود را بررسی کنید.';
            if (isResend) setOtpError(netErr);
            else setPhoneError(netErr);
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
            if (!resendBtn.disabled && currentIdentifier) {
                submitOtpRequest(currentIdentifier, true);
            }
        });
    }

    if (editPhoneBtn) {
        editPhoneBtn.addEventListener('click', () => {
            if (!editPhoneBtn.disabled) showPhoneStep();
        });
    }

    function fillOtpFromString(rawDigits) {
        const clean = toEnglishDigits(rawDigits).replace(/\D/g, '').slice(0, otpBoxes.length);
        if (!clean) return;
        clean.split('').forEach((ch, i) => {
            if (otpBoxes[i]) otpBoxes[i].value = toPersianDigits(ch);
        });
        const focusIdx = Math.min(clean.length, otpBoxes.length - 1);
        otpBoxes[focusIdx]?.focus();
        if (clean.length === otpBoxes.length) {
            otpForm?.requestSubmit();
        }
    }

    otpBoxes.forEach((box, idx) => {
        box.addEventListener('focus', () => {
            box.select();
        });

        box.addEventListener('input', () => {
            const clean = toEnglishDigits(box.value).replace(/\D/g, '');
            setOtpError('');

            if (clean.length > 1) {
                fillOtpFromString(clean);
                return;
            }

            box.value = clean ? toPersianDigits(clean) : '';

            if (box.value && idx < otpBoxes.length - 1) {
                otpBoxes[idx + 1].focus();
            }

            if (otpBoxes.every((b) => toEnglishDigits(b.value).length === 1)) {
                otpForm?.requestSubmit();
            }
        });

        box.addEventListener('change', () => {
            if (idx === 0) {
                const clean = toEnglishDigits(box.value).replace(/\D/g, '');
                if (clean.length > 1) {
                    fillOtpFromString(clean);
                }
            }
        });

        box.addEventListener('keydown', (e) => {
            if (e.key === 'Backspace' && !box.value && idx > 0) {
                otpBoxes[idx - 1].value = '';
                otpBoxes[idx - 1].focus();
            } else if (e.key === 'ArrowLeft' && idx > 0) {
                e.preventDefault();
                otpBoxes[idx - 1].focus();
            } else if (e.key === 'ArrowRight' && idx < otpBoxes.length - 1) {
                e.preventDefault();
                otpBoxes[idx + 1].focus();
            }
        });

        box.addEventListener('paste', (e) => {
            e.preventDefault();
            const pasted = e.clipboardData?.getData('text') || '';
            fillOtpFromString(pasted);
        });
    });

    if (otpForm) {
        otpForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            if (isSubmitting) return;

            const code = otpBoxes.map((b) => toEnglishDigits(b.value).replace(/\D/g, '')).join('');
            if (code.length !== 4) {
                setOtpError('لطفاً هر ۴ رقم کد تأیید را وارد کنید.');
                const firstEmpty = otpBoxes.find((b) => !b.value);
                firstEmpty?.focus();
                return;
            }

            isSubmitting = true;
            setLoading(otpBtn, true);
            abortWebOtp();

            try {
                const res = await fetch('/Account/VerifyOtp', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': getAntiForgery()
                    },
                    body: JSON.stringify({ identifier: currentIdentifier, code, returnUrl })
                });

                const data = await res.json().catch(() => null);
                if (!res.ok || !data?.success) {
                    setOtpError(toPersianDigits(data?.message || 'کد تأیید واردشده معتبر نیست.'));
                    return;
                }

                window.location.href = data.redirectUrl || '/';
            } catch {
                setOtpError('خطای شبکه رخ داد. لطفاً دوباره تلاش کنید.');
            } finally {
                isSubmitting = false;
                setLoading(otpBtn, false);
            }
        });
    }
})();
