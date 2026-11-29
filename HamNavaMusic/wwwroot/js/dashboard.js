(() => {
    const PERSIAN_DIGITS = ['۰', '۱', '۲', '۳', '۴', '۵', '۶', '۷', '۸', '۹'];

    function toPersianDigits(input) {
        return String(input ?? '').replace(/\d/g, (d) => PERSIAN_DIGITS[Number(d)]);
    }

    function toEnglishDigits(input) {
        return String(input ?? '')
            .replace(/[\u06F0-\u06F9]/g, (d) => String(d.charCodeAt(0) - 0x06F0))
            .replace(/[\u0660-\u0669]/g, (d) => String(d.charCodeAt(0) - 0x0660));
    }

    function getAntiForgeryToken() {
        const el = document.querySelector('input[name="__RequestVerificationToken"]') ||
                   document.querySelector('meta[name="csrf-token"]');
        if (!el) return '';
        return el.tagName === 'META' ? el.getAttribute('content') || '' : el.value || '';
    }

    function showToast(message, kind = 'info') {
        const stack = document.getElementById('hn-toast-stack');
        if (!stack) return;
        const toast = document.createElement('div');
        toast.className = `hn-toast ${kind === 'success' ? 'hn-toast--success' : kind === 'error' ? 'hn-toast--error' : ''}`;
        toast.setAttribute('role', 'status');
        toast.textContent = toPersianDigits(message);
        stack.appendChild(toast);
        setTimeout(() => {
            toast.style.opacity = '0';
            toast.style.transition = 'opacity 0.25s ease';
            setTimeout(() => toast.remove(), 260);
        }, 4200);
    }

    async function postJson(url, payload) {
        const res = await fetch(url, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': getAntiForgeryToken()
            },
            body: JSON.stringify(payload)
        });
        const data = await res.json().catch(() => null);
        if (!res.ok) {
            return {
                success: false,
                message: data?.message || 'خطا در ارتباط با سرور. لطفاً دوباره تلاش کنید.',
                data
            };
        }
        return data || { success: true };
    }

    function openModal(title, bodyHtml) {
        const backdrop = document.getElementById('hn-modal-backdrop');
        const titleEl = document.getElementById('hn-modal-title');
        const bodyEl = document.getElementById('hn-modal-body');
        if (!backdrop || !titleEl || !bodyEl) return;
        titleEl.textContent = title;
        bodyEl.innerHTML = bodyHtml;
        backdrop.classList.add('is-open');
        document.body.style.overflow = 'hidden';
    }

    function closeModal() {
        const backdrop = document.getElementById('hn-modal-backdrop');
        if (!backdrop) return;
        backdrop.classList.remove('is-open');
        document.body.style.overflow = '';
    }

    // Sidebar Mobile Drawer
    const menuBtn = document.getElementById('hn-sidebar-toggle');
    const sidebar = document.getElementById('hn-sidebar');
    const backdrop = document.getElementById('hn-sidebar-backdrop');

    const closeSidebar = () => {
        sidebar?.classList.remove('is-open');
        backdrop?.classList.remove('is-visible');
        menuBtn?.setAttribute('aria-expanded', 'false');
    };

    menuBtn?.addEventListener('click', () => {
        const open = !sidebar?.classList.contains('is-open');
        sidebar?.classList.toggle('is-open', open);
        backdrop?.classList.toggle('is-visible', open);
        menuBtn.setAttribute('aria-expanded', open ? 'true' : 'false');
    });

    backdrop?.addEventListener('click', closeSidebar);

    // Header Dropdowns (Notifications & Profile)
    const dropdownTriggers = document.querySelectorAll('[data-hn-dropdown]');
    function closeAllDropdowns() {
        document.querySelectorAll('.hn-dropdown.is-open').forEach((d) => d.classList.remove('is-open'));
    }

    dropdownTriggers.forEach((btn) => {
        btn.addEventListener('click', (e) => {
            e.stopPropagation();
            const targetId = btn.getAttribute('data-hn-dropdown');
            const target = targetId ? document.getElementById(targetId) : null;
            const willOpen = target && !target.classList.contains('is-open');
            closeAllDropdowns();
            if (willOpen && target) target.classList.add('is-open');
        });
    });

    document.addEventListener('click', (e) => {
        if (!e.target.closest('.hn-dropdown-wrap')) {
            closeAllDropdowns();
        }
    });

    // Mark all notifications read
    const markAllBtn = document.getElementById('hn-mark-all-read');
    markAllBtn?.addEventListener('click', async () => {
        const res = await postJson('/Dashboard/MarkAllNotificationsRead', {});
        if (res.success) {
            document.querySelectorAll('.hn-notif-item.is-unread').forEach((item) => item.classList.remove('is-unread'));
            const dot = document.getElementById('hn-notif-badge');
            if (dot) dot.remove();
            showToast('همه اعلان‌ها خوانده شدند.', 'success');
        }
    });

    // Global Modal Close
    document.getElementById('hn-modal-close')?.addEventListener('click', closeModal);
    document.getElementById('hn-modal-backdrop')?.addEventListener('click', (e) => {
        if (e.target.id === 'hn-modal-backdrop') closeModal();
    });

    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape') {
            closeModal();
            closeSidebar();
            closeAllDropdowns();
        }
    });

    // Flash message toast from TempData
    const flashSuccess = document.getElementById('hn-flash-success')?.value;
    const flashError = document.getElementById('hn-flash-error')?.value;
    if (flashSuccess) showToast(flashSuccess, 'success');
    if (flashError) showToast(flashError, 'error');

    window.HamNavaDashboard = {
        toPersianDigits,
        toEnglishDigits,
        getAntiForgeryToken,
        showToast,
        postJson,
        openModal,
        closeModal
    };
})();
