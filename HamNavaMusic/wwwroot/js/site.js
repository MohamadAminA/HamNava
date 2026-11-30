/**
 * Hamnava (هم نوا) Music Academy — Interactive Showcase & Presentation Script
 * Strictly client-side visual presentation and test-data carousels ready for backend binding.
 */
(() => {
    // 1. Non-functional decorative links/buttons stay inert (never blocks tel: or external links)
    document.querySelectorAll('[data-decorative="true"]').forEach((el) => {
        el.addEventListener('click', (event) => event.preventDefault());
    });

    // 2. Shared RTL/LTR sliding carousel initializer
    function initTrackCarousel(config) {
        const track = document.querySelector(config.trackSelector);
        const viewport = document.querySelector(config.viewportSelector);
        const prevBtn = document.querySelector(config.prevSelector);
        const nextBtn = document.querySelector(config.nextSelector);
        const dots = Array.from(document.querySelectorAll(config.dotSelector));
        if (!track || !viewport) return;

        const items = Array.from(track.children);
        if (!items.length) return;

        let currentIndex = 0;

        const getVisibleCount = () => {
            const firstWidth = items[0].getBoundingClientRect().width;
            if (!firstWidth) return 1;
            return Math.max(1, Math.round(viewport.getBoundingClientRect().width / firstWidth));
        };

        const getMaxIndex = () => Math.max(0, items.length - getVisibleCount());

        const syncUI = () => {
            const maxIdx = getMaxIndex();
            currentIndex = Math.max(0, Math.min(currentIndex, maxIdx));

            const offset = items[0].offsetLeft - items[currentIndex].offsetLeft;
            track.style.transform = `translateX(${offset}px)`;

            if (dots.length) {
                const activeDot = maxIdx === 0
                    ? 0
                    : Math.min(dots.length - 1, Math.round((currentIndex / maxIdx) * (dots.length - 1)));
                dots.forEach((dot, idx) => {
                    dot.classList.toggle(config.activeDotClass, idx === activeDot);
                    dot.setAttribute('aria-current', idx === activeDot ? 'true' : 'false');
                });
            }

            if (prevBtn) prevBtn.disabled = currentIndex === 0;
            if (nextBtn) nextBtn.disabled = currentIndex >= maxIdx;
        };

        if (prevBtn) {
            prevBtn.addEventListener('click', () => {
                const maxIdx = getMaxIndex();
                currentIndex = currentIndex > 0 ? currentIndex - 1 : maxIdx;
                syncUI();
            });
        }

        if (nextBtn) {
            nextBtn.addEventListener('click', () => {
                const maxIdx = getMaxIndex();
                currentIndex = currentIndex < maxIdx ? currentIndex + 1 : 0;
                syncUI();
            });
        }

        dots.forEach((dot, idx) => {
            dot.addEventListener('click', () => {
                const maxIdx = getMaxIndex();
                currentIndex = dots.length > 1
                    ? Math.round((idx / (dots.length - 1)) * maxIdx)
                    : 0;
                syncUI();
            });
        });

        window.addEventListener('resize', syncUI, { passive: true });
        syncUI();
    }

    // Section 4 — About ("دنیای هم نوا") Showcase Switcher
    const aboutPills = Array.from(document.querySelectorAll('.about-pill-btn'));
    const aboutImg = document.getElementById('about-showcase-img');
    const aboutTitle = document.getElementById('about-showcase-title');

    aboutPills.forEach((pill) => {
        pill.addEventListener('click', () => {
            if (!aboutImg || !aboutTitle) return;
            aboutPills.forEach((p) => {
                p.classList.remove('about-pill-btn--active');
                p.setAttribute('aria-pressed', 'false');
            });
            pill.classList.add('about-pill-btn--active');
            pill.setAttribute('aria-pressed', 'true');

            const nextSrc = pill.dataset.img;
            const nextAlt = pill.dataset.alt || pill.textContent.trim();
            const nextTitle = pill.dataset.title || pill.textContent.trim();

            aboutImg.classList.add('is-switching');
            setTimeout(() => {
                if (nextSrc) aboutImg.src = nextSrc;
                aboutImg.alt = nextAlt;
                aboutTitle.textContent = nextTitle;
                aboutImg.classList.remove('is-switching');
            }, 140);
        });
    });

    // Section 5 — Teachers Carousel
    initTrackCarousel({
        viewportSelector: '#teachers-viewport',
        trackSelector: '#teachers-track',
        prevSelector: '#teachers-prev',
        nextSelector: '#teachers-next',
        dotSelector: '#teachers-dots .teacher-dot',
        activeDotClass: 'teacher-dot--active'
    });

    // Section 6 — Student Portfolio Switcher & Inline Video Preview
    const studentThumbs = Array.from(document.querySelectorAll('.student-thumb-card'));
    const featuredImg = document.getElementById('student-featured-img');
    const featuredVideo = document.getElementById('student-featured-video');
    const featuredName = document.getElementById('student-featured-name');
    const featuredBadge = document.getElementById('student-featured-badge');
    const featuredMeta = document.getElementById('student-featured-meta');
    const studentPlayBtn = document.getElementById('student-play-btn');
    const studentPrevBtn = document.getElementById('students-prev');
    const studentNextBtn = document.getElementById('students-next');

    const studentItems = [
        featuredImg ? {
            name: featuredName ? featuredName.textContent.trim() : '',
            badge: featuredBadge ? featuredBadge.textContent.trim() : '',
            meta: featuredMeta ? featuredMeta.textContent.trim() : '',
            img: featuredImg.getAttribute('src') || '',
            alt: featuredImg.getAttribute('alt') || '',
            video: featuredImg.dataset.video || '',
            thumbIndex: -1
        } : null,
        ...studentThumbs.map((card, idx) => ({
            name: card.dataset.name || '',
            badge: card.dataset.badge || '',
            meta: card.dataset.meta || '',
            img: card.dataset.img || '',
            alt: card.dataset.alt || card.dataset.name || '',
            video: card.dataset.video || '',
            thumbIndex: idx
        }))
    ].filter(Boolean);

    let activeStudentIdx = 0;

    function stopStudentVideo() {
        if (!featuredVideo) return;
        featuredVideo.pause();
        featuredVideo.removeAttribute('src');
        featuredVideo.hidden = true;
        if (featuredImg) featuredImg.hidden = false;
        if (studentPlayBtn) studentPlayBtn.hidden = false;
    }

    function selectStudent(index) {
        if (!studentItems.length || !featuredImg || !featuredName || !featuredBadge || !featuredMeta) return;
        activeStudentIdx = (index + studentItems.length) % studentItems.length;
        const item = studentItems[activeStudentIdx];

        studentThumbs.forEach((c, idx) => {
            const isActive = idx === item.thumbIndex;
            c.classList.toggle('is-active', isActive);
            c.setAttribute('aria-pressed', isActive ? 'true' : 'false');
        });

        stopStudentVideo();
        featuredImg.classList.add('is-switching');
        setTimeout(() => {
            featuredImg.src = item.img || featuredImg.src;
            featuredImg.alt = item.alt || item.name || '';
            featuredName.textContent = item.name;
            featuredBadge.textContent = item.badge;
            featuredMeta.textContent = item.meta;
            featuredImg.dataset.video = item.video || '';
            featuredImg.classList.remove('is-switching');
        }, 120);
    }

    studentThumbs.forEach((card, idx) => {
        card.addEventListener('click', () => selectStudent(idx + 1));
    });

    if (studentPrevBtn) {
        studentPrevBtn.addEventListener('click', () => selectStudent(activeStudentIdx - 1));
    }
    if (studentNextBtn) {
        studentNextBtn.addEventListener('click', () => selectStudent(activeStudentIdx + 1));
    }

    if (studentPlayBtn && featuredVideo && featuredImg) {
        studentPlayBtn.addEventListener('click', () => {
            const videoUrl = featuredImg.dataset.video;
            if (!videoUrl) {
                const videoIdx = studentItems.findIndex((item) => Boolean(item.video));
                if (videoIdx !== -1) {
                    selectStudent(videoIdx);
                    setTimeout(() => {
                        const targetUrl = studentItems[videoIdx].video;
                        if (targetUrl) {
                            featuredImg.hidden = true;
                            studentPlayBtn.hidden = true;
                            featuredVideo.src = targetUrl;
                            featuredVideo.hidden = false;
                            featuredVideo.play().catch(() => {});
                        }
                    }, 150);
                }
                return;
            }
            featuredImg.hidden = true;
            studentPlayBtn.hidden = true;
            featuredVideo.src = videoUrl;
            featuredVideo.hidden = false;
            featuredVideo.play().catch(() => {});
        });

        featuredVideo.addEventListener('ended', stopStudentVideo);
    }

    // Section 6.5 — Dynamic Pricing Section (Payment Tabs, Teacher Overrides & Enrollment Preservation)
    const pricingRoot = document.getElementById('pricing');
    const pricingGrid = document.getElementById('pricing-cards-grid');
    const pricingTabBtns = Array.from(document.querySelectorAll('[data-payment-tab]'));
    const teacherFilterEl = document.getElementById('pricing-teacher-select');
    const upfrontTabLabelEl = document.getElementById('pricing-upfront-tab-label');

    if (pricingRoot && pricingGrid) {
        const PERSIAN_DIGITS = ['۰', '۱', '۲', '۳', '۴', '۵', '۶', '۷', '۸', '۹'];
        const toPersianDigits = (val) => String(val ?? '').replace(/\d/g, (d) => PERSIAN_DIGITS[Number(d)]);
        const formatToman = (num) => toPersianDigits(Math.round(Number(num) || 0).toLocaleString('en-US'));
        const escapeHtml = (str) => String(str ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');

        const isStudent = pricingRoot.dataset.isStudent === 'true';
        const enrollBaseUrl = pricingRoot.dataset.enrollUrl || '/Student/Dashboard/Enroll';
        const loginBaseUrl = pricingRoot.dataset.loginUrl || '/Account/Login';
        let activePaymentType = Number(pricingRoot.dataset.activePaymentType || 2) === 1 ? 1 : 2;
        let selectedTeacherId = pricingRoot.dataset.selectedTeacherId ? Number(pricingRoot.dataset.selectedTeacherId) : null;

        const buildSelectHref = (planId, paymentType) => {
            const params = new URLSearchParams();
            params.set('planId', String(planId));
            params.set('paymentType', String(paymentType));
            if (selectedTeacherId && selectedTeacherId > 0) {
                params.set('teacherId', String(selectedTeacherId));
            }
            const targetEnroll = `${enrollBaseUrl}?${params.toString()}`;
            return isStudent
                ? targetEnroll
                : `${loginBaseUrl}?returnUrl=${encodeURIComponent(targetEnroll)}`;
        };

        const syncCardSelectLinks = () => {
            pricingGrid.querySelectorAll('.pricing-select-btn').forEach((btn) => {
                const planId = Number(btn.dataset.planId || 0);
                if (planId > 0) {
                    btn.setAttribute('href', buildSelectHref(planId, activePaymentType));
                }
            });
        };

        const bindSelectionPersistence = () => {
            pricingGrid.querySelectorAll('.pricing-select-btn').forEach((btn) => {
                btn.addEventListener('click', () => {
                    const planId = Number(btn.dataset.planId || 0);
                    try {
                        sessionStorage.setItem('hamnava_selected_plan', JSON.stringify({
                            planId,
                            paymentType: activePaymentType,
                            teacherId: selectedTeacherId
                        }));
                    } catch { /* ignore storage errors */ }
                });
            });
        };

        const applyPaymentMode = (paymentType, animate = true) => {
            activePaymentType = paymentType === 1 ? 1 : 2;
            const isUpfront = activePaymentType === 2;

            pricingRoot.dataset.activePaymentType = String(activePaymentType);
            pricingGrid.dataset.mode = isUpfront ? 'upfront' : 'monthly';

            pricingTabBtns.forEach((btn) => {
                const isThis = Number(btn.dataset.paymentTab) === activePaymentType;
                btn.classList.toggle('pricing-tab-btn--active', isThis);
                btn.setAttribute('aria-selected', isThis ? 'true' : 'false');
            });

            pricingGrid.querySelectorAll('.pricing-card').forEach((card) => {
                const priceEl = card.querySelector('.pricing-current-price');
                if (!priceEl) return;

                const nextText = isUpfront
                    ? (card.dataset.discFormatted || formatToman(card.dataset.discPrice))
                    : (card.dataset.stdFormatted || formatToman(card.dataset.stdPrice));

                if (!animate) {
                    priceEl.textContent = nextText;
                    return;
                }

                priceEl.classList.add('is-price-updating');
                setTimeout(() => {
                    priceEl.textContent = nextText;
                    priceEl.classList.remove('is-price-updating');
                }, 130);
            });

            syncCardSelectLinks();
        };

        pricingTabBtns.forEach((btn) => {
            btn.addEventListener('click', () => {
                const nextType = Number(btn.dataset.paymentTab || 2);
                if (nextType !== activePaymentType) {
                    applyPaymentMode(nextType, true);
                }
            });
        });

        const renderPlansFromApi = (plans) => {
            if (!plans || !plans.length) {
                pricingGrid.innerHTML = '<div class="pricing-empty-state">در حال حاضر پلن فعالی برای نمایش وجود ندارد.</div>';
                return;
            }

            pricingGrid.innerHTML = plans.map((plan) => {
                const stdFormatted = formatToman(plan.standardPricePerSession);
                const discFormatted = formatToman(plan.discountedPricePerSession);
                const hasDiscount = Number(plan.discountPercentage) > 0
                    && Number(plan.discountedPricePerSession) < Number(plan.standardPricePerSession);
                const currentFormatted = activePaymentType === 2 ? discFormatted : stdFormatted;
                const badgeText = plan.popularBadgeText || 'محبوب‌ترین انتخاب';
                const featuresHtml = Array.isArray(plan.features) && plan.features.length
                    ? `<ul class="pricing-features-list">${plan.features.map((f) => `
                        <li class="pricing-feature-item">
                            <span class="pricing-feature-check" aria-hidden="true">
                                <svg viewBox="0 0 20 20" fill="none">
                                    <path d="M4.5 10.5L8.2 14.2L15.5 6.5" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" />
                                </svg>
                            </span>
                            <span>${escapeHtml(f)}</span>
                        </li>`).join('')}</ul>`
                    : '';

                return `
                    <article class="pricing-card ${plan.isPopular ? 'pricing-card--popular' : ''}"
                             data-plan-id="${Number(plan.planId)}"
                             data-duration-minutes="${Number(plan.durationMinutes)}"
                             data-std-price="${Number(plan.standardPricePerSession)}"
                             data-disc-price="${Number(plan.discountedPricePerSession)}"
                             data-std-formatted="${escapeHtml(stdFormatted)}"
                             data-disc-formatted="${escapeHtml(discFormatted)}"
                             data-upfront-months="${Number(plan.upfrontPaymentPeriodMonths)}"
                             data-upfront-label="${escapeHtml(plan.upfrontPeriodLabel)}"
                             data-discount-percent="${Number(plan.discountPercentage)}">
                        ${plan.isPopular ? `
                            <div class="pricing-flame-aura" aria-hidden="true"></div>
                            <div class="pricing-popular-badge">
                                <svg viewBox="0 0 24 24" aria-hidden="true">
                                    <path d="M13.5 2.2c.4 2.7-.8 4.6-2.2 6.2-1.1 1.3-1.8 2.4-1.6 3.9.1 1 .8 1.9 1.8 2.2-.6-1-.4-2.3.5-3.2.8-.8 1.5-1.6 1.7-2.8 1.9 1.5 3.1 3.7 3.1 6.1a5.8 5.8 0 0 1-11.6 0c0-3.2 2-5.7 4.2-7.8 1.6-1.5 3.2-2.9 4.1-4.6Z" />
                                </svg>
                                <span>${escapeHtml(badgeText)}</span>
                            </div>` : ''}
                        ${hasDiscount ? `
                            <div class="pricing-discount-badge" aria-label="${toPersianDigits(plan.discountPercentage)} درصد تخفیف">
                                <span class="ltr-num">${toPersianDigits(plan.discountPercentage)}٪</span>
                                <span>تخفیف</span>
                            </div>` : ''}
                        <div class="pricing-card-watermark" aria-hidden="true">
                            <svg viewBox="0 0 160 120" fill="none">
                                <ellipse cx="80" cy="64" rx="54" ry="38" stroke="currentColor" stroke-width="1.5" />
                                <ellipse cx="80" cy="64" rx="34" ry="22" stroke="currentColor" stroke-width="1.2" />
                                <circle cx="80" cy="64" r="10" stroke="currentColor" stroke-width="1.2" />
                            </svg>
                        </div>
                        <header class="pricing-card-header">
                            <h3 class="pricing-card-name">${escapeHtml(plan.planName)}</h3>
                            <div class="pricing-card-meta-row">
                                <span class="pricing-duration-chip">${toPersianDigits(plan.durationMinutes)} دقیقه هر جلسه</span>
                                ${plan.hasTeacherOverride ? '<span class="pricing-teacher-chip">تعرفه اختصاصی استاد</span>' : ''}
                            </div>
                        </header>
                        <div class="pricing-price-block">
                            <div class="pricing-old-price-slot ${hasDiscount ? 'has-discount' : 'no-discount'}">
                                ${hasDiscount ? `<span class="pricing-old-price ltr-num">${escapeHtml(stdFormatted)}</span>` : ''}
                            </div>
                            <div class="pricing-current-price ltr-num">${escapeHtml(currentFormatted)}</div>
                            <p class="pricing-price-unit">تومان به ازای هر جلسه</p>
                            <p class="pricing-period-note">در پرداخت ${escapeHtml(plan.upfrontPeriodLabel)}</p>
                        </div>
                        ${plan.description ? `<p class="pricing-card-desc">${escapeHtml(plan.description)}</p>` : ''}
                        <div class="pricing-card-divider" aria-hidden="true"></div>
                        ${featuresHtml}
                        <div class="pricing-card-footer">
                            <a href="${escapeHtml(buildSelectHref(plan.planId, activePaymentType))}"
                               class="pricing-select-btn ${plan.isPopular ? 'pricing-select-btn--popular' : ''}"
                               data-plan-id="${Number(plan.planId)}">
                                <span>انتخاب این پلن</span>
                                <span class="pricing-select-arrow" aria-hidden="true">
                                    <svg viewBox="0 0 20 20" fill="none">
                                        <path d="M12.5 5.5L7.5 10L12.5 14.5" stroke="currentColor" stroke-width="2.1" stroke-linecap="round" stroke-linejoin="round" />
                                    </svg>
                                </span>
                            </a>
                        </div>
                    </article>`;
            }).join('');

            bindSelectionPersistence();
        };

        if (teacherFilterEl) {
            teacherFilterEl.addEventListener('change', async () => {
                selectedTeacherId = teacherFilterEl.value ? Number(teacherFilterEl.value) : null;
                pricingRoot.dataset.selectedTeacherId = selectedTeacherId ? String(selectedTeacherId) : '';
                const url = selectedTeacherId
                    ? `/home/pricing-plans?teacherId=${selectedTeacherId}`
                    : '/home/pricing-plans';
                try {
                    const res = await fetch(url);
                    const data = await res.json().catch(() => null);
                    if (res.ok && data?.success) {
                        if (upfrontTabLabelEl && data.upfrontTabLabel) {
                            upfrontTabLabelEl.textContent = data.upfrontTabLabel;
                        }
                        renderPlansFromApi(data.plans || []);
                    }
                } catch { /* retain current rendered plans on transient failure */ }
            });
        }

        bindSelectionPersistence();
        syncCardSelectLinks();
    }

    // Section 7 — Blog Carousel
    initTrackCarousel({
        viewportSelector: '#blog-viewport',
        trackSelector: '#blog-track',
        prevSelector: '#blog-prev',
        nextSelector: '#blog-next',
        dotSelector: '#blog-dots .blog-dot',
        activeDotClass: 'blog-dot--active'
    });

    // Section 9 — Quick Contact Form (submits to backend /home/contact)
    const contactForm = document.getElementById('contact-quick-form');
    const contactStatus = document.getElementById('contact-form-status');
    if (contactForm && contactStatus) {
        contactForm.addEventListener('submit', async (event) => {
            event.preventDefault();
            const nameVal = document.getElementById('contact-name')?.value.trim() || '';
            const phoneVal = document.getElementById('contact-phone')?.value.trim() || '';
            const msgVal = document.getElementById('contact-message')?.value.trim() || '';

            if (!nameVal || !phoneVal || !msgVal) {
                contactStatus.textContent = 'لطفاً نام، شماره تماس و متن پیام را کامل وارد کنید.';
                return;
            }

            if (typeof window.grecaptcha !== 'undefined' && !window.grecaptcha.getResponse()) {
                contactStatus.textContent = 'لطفاً تیک امنیتی «من ربات نیستم» را بزنید.';
                return;
            }

            contactStatus.textContent = 'در حال ارسال پیام...';
            try {
                const res = await fetch('/home/contact', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ name: nameVal, phone: phoneVal, message: msgVal })
                });
                const data = await res.json().catch(() => null);
                if (res.ok && data?.success) {
                    contactStatus.textContent = data.message || 'پیام شما با موفقیت ثبت شد.';
                    contactForm.reset();
                    if (typeof window.grecaptcha !== 'undefined') window.grecaptcha.reset();
                } else {
                    contactStatus.textContent = data?.message || 'خطا در ارسال پیام. لطفاً دوباره تلاش کنید.';
                }
            } catch {
                contactStatus.textContent = 'خطا در ارتباط با سرور.';
            }
        });
    }

    // 10. Scroll Reveal Animations (Smooth entrance on scroll)
    const revealSelectors = [
        '.section-header',
        '.feature-card',
        '.instrument-card',
        '.teacher-card',
        '.student-showcase-grid',
        '.student-thumb-card',
        '.free-trial-card',
        '.pricing-card',
        '.blog-card',
        '.contact-info-card',
        '.contact-map-wrapper',
        '.about-grid',
        '.footer-grid'
    ];

    const revealElements = document.querySelectorAll(revealSelectors.join(','));
    if ('IntersectionObserver' in window) {
        const revealObserver = new IntersectionObserver((entries, observer) => {
            entries.forEach((entry) => {
                if (entry.isIntersecting) {
                    entry.target.classList.add('is-revealed');
                    observer.unobserve(entry.target);
                }
            });
        }, {
            root: null,
            rootMargin: '0px 0px -40px 0px',
            threshold: 0.12
        });

        revealElements.forEach((el) => {
            el.classList.add('reveal-on-scroll');
            revealObserver.observe(el);
        });
    } else {
        revealElements.forEach((el) => el.classList.add('is-revealed'));
    }
})();
