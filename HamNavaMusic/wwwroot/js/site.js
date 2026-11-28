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

    // Section 7 — Blog Carousel
    initTrackCarousel({
        viewportSelector: '#blog-viewport',
        trackSelector: '#blog-track',
        prevSelector: '#blog-prev',
        nextSelector: '#blog-next',
        dotSelector: '#blog-dots .blog-dot',
        activeDotClass: 'blog-dot--active'
    });

    // Section 9 — Quick Contact Form (client-side validation & reCAPTCHA check; ready for backend hookup)
    const contactForm = document.getElementById('contact-quick-form');
    const contactStatus = document.getElementById('contact-form-status');
    if (contactForm && contactStatus) {
        contactForm.addEventListener('submit', (event) => {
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

            contactStatus.textContent = 'پیام شما آماده ارسال است (پس از اتصال به سرور ثبت می‌شود).';
            contactForm.reset();
            if (typeof window.grecaptcha !== 'undefined') {
                window.grecaptcha.reset();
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
