(() => {
    const D = window.HamNavaDashboard;
    const gridEl = document.getElementById('rep-charts-grid');
    const loginsEl = document.getElementById('rep-recent-logins');
    const tooltipEl = document.getElementById('rep-tooltip');
    const fromInput = document.getElementById('rep-from');
    const toInput = document.getElementById('rep-to');
    const applyBtn = document.getElementById('rep-apply');
    const granButtons = Array.from(document.querySelectorAll('[data-granularity]'));
    const presetButtons = Array.from(document.querySelectorAll('.js-preset'));

    let currentGranularity = 'daily';
    let lastData = null;

    function esc(v) {
        return String(v ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    }

    function fmtNum(val, isCurrency) {
        const num = Number(val || 0);
        const formatted = Math.round(num).toLocaleString('en-US');
        return D.toPersianDigits(formatted) + (isCurrency ? ' تومان' : '');
    }

    function fmtAxis(val) {
        const num = Number(val || 0);
        if (num >= 1_000_000_000) return D.toPersianDigits((num / 1_000_000_000).toFixed(1).replace(/\.0$/, '')) + ' م.ت';
        if (num >= 1_000_000) return D.toPersianDigits((num / 1_000_000).toFixed(1).replace(/\.0$/, '')) + ' م';
        if (num >= 10_000) return D.toPersianDigits((num / 1_000).toFixed(0)) + ' هـ';
        return D.toPersianDigits(Math.round(num).toLocaleString('en-US'));
    }

    function setActiveGranularity(gran) {
        currentGranularity = gran;
        granButtons.forEach((b) => {
            b.classList.toggle('is-active', b.dataset.granularity === gran);
        });
    }

    async function loadReports() {
        const fromVal = D.toEnglishDigits(fromInput?.value || '').trim();
        const toVal = D.toEnglishDigits(toInput?.value || '').trim();
        const params = new URLSearchParams({
            from: fromVal,
            to: toVal,
            granularity: currentGranularity
        });

        applyBtn.disabled = true;
        try {
            const res = await fetch(`/Admin/Reports/Data?${params.toString()}`);
            if (!res.ok) throw new Error('Request failed');
            const data = await res.json();
            lastData = data;
            if (fromInput && data.fromJalali) fromInput.value = data.fromJalali;
            if (toInput && data.toJalali) toInput.value = data.toJalali;
            renderCharts(data);
            renderRecentLogins(data.recentLogins || []);
        } catch {
            D.showToast('خطا در دریافت اطلاعات گزارشات.', 'error');
        } finally {
            applyBtn.disabled = false;
        }
    }

    function renderCharts(data) {
        const charts = data.charts || [];
        const labels = data.labels || [];

        if (!charts.length) {
            gridEl.innerHTML = '<div class="hn-card"><div class="hn-empty">داده‌ای برای نمایش وجود ندارد.</div></div>';
            return;
        }

        gridEl.innerHTML = charts.map((c) => {
            const legendHtml = c.series.length > 1
                ? `<div class="hn-chart-legend">${c.series.map((s) =>
                    `<span class="hn-chart-legend-item"><span class="hn-chart-dot" style="background:${esc(s.color)}"></span><span>${esc(s.label)}</span></span>`
                  ).join('')}</div>`
                : '';

            return `
                <section class="hn-card hn-chart-card">
                    <div class="hn-chart-head">
                        <h2 class="hn-card-title">${esc(c.title)}</h2>
                        <div class="hn-chart-stat">
                            <span>${fmtNum(c.summaryValue, c.isCurrency)}</span>
                            <small>${esc(c.summaryLabel)}</small>
                        </div>
                    </div>
                    ${legendHtml}
                    <div class="hn-chart-wrap">
                        <canvas data-chart-key="${esc(c.key)}"></canvas>
                    </div>
                </section>`;
        }).join('');

        requestAnimationFrame(() => {
            charts.forEach((c) => {
                const canvas = gridEl.querySelector(`canvas[data-chart-key="${CSS.escape(c.key)}"]`);
                if (canvas) drawChart(canvas, labels, c);
            });
        });
    }

    function drawChart(canvas, labels, chart) {
        const rect = canvas.parentElement.getBoundingClientRect();
        const width = Math.max(260, Math.floor(rect.width));
        const height = Math.max(180, Math.floor(rect.height));
        const dpr = Math.min(window.devicePixelRatio || 1, 2);

        canvas.width = width * dpr;
        canvas.height = height * dpr;
        const ctx = canvas.getContext('2d');
        ctx.scale(dpr, dpr);

        const padTop = 14;
        const padBottom = 28;
        const padLeft = 14;
        const padRight = 54;
        const plotW = Math.max(60, width - padLeft - padRight);
        const plotH = Math.max(60, height - padTop - padBottom);

        const seriesList = chart.series || [];
        const n = labels.length;
        let maxVal = 0;
        for (const s of seriesList) {
            for (const v of (s.values || [])) {
                if (Number(v) > maxVal) maxVal = Number(v);
            }
        }
        if (maxVal <= 0) maxVal = 4;
        const yMax = niceMax(maxVal);

        // Background grid & Y labels (right side for RTL)
        ctx.font = '11px Vazirmatn, Tahoma, sans-serif';
        ctx.textAlign = 'left';
        ctx.textBaseline = 'middle';
        const ticks = 4;
        for (let i = 0; i <= ticks; i++) {
            const ratio = i / ticks;
            const y = padTop + plotH - ratio * plotH;
            ctx.strokeStyle = i === 0 ? 'rgba(60,40,28,0.22)' : 'rgba(60,40,28,0.08)';
            ctx.lineWidth = 1;
            ctx.beginPath();
            ctx.moveTo(padLeft, y);
            ctx.lineTo(padLeft + plotW, y);
            ctx.stroke();

            ctx.fillStyle = '#6E5A4F';
            ctx.fillText(fmtAxis(yMax * ratio), padLeft + plotW + 8, y);
        }

        if (n === 0) return;

        // X labels (throttled to avoid overlap)
        const maxXLabels = Math.max(2, Math.floor(plotW / 72));
        const step = Math.max(1, Math.ceil(n / maxXLabels));
        ctx.textAlign = 'center';
        ctx.textBaseline = 'top';
        ctx.fillStyle = '#6E5A4F';

        const useBars = n <= 16 || seriesList.length > 1;
        const slotW = plotW / n;

        for (let i = 0; i < n; i++) {
            if (i % step !== 0 && i !== n - 1) continue;
            const x = n === 1 ? padLeft + plotW / 2 : (useBars ? padLeft + (i + 0.5) * slotW : padLeft + (i / (n - 1)) * plotW);
            ctx.fillText(labels[i], x, padTop + plotH + 8);
        }

        const hitTargets = [];

        if (useBars) {
            const groupW = Math.min(36, slotW * 0.72);
            const barCount = seriesList.length;
            const singleBarW = Math.max(4, (groupW - (barCount - 1) * 3) / barCount);

            for (let i = 0; i < n; i++) {
                const slotCenter = padLeft + (i + 0.5) * slotW;
                const startX = slotCenter - (barCount * singleBarW + (barCount - 1) * 3) / 2;
                for (let sIdx = 0; sIdx < barCount; sIdx++) {
                    const val = Number(seriesList[sIdx].values[i] || 0);
                    const barH = (val / yMax) * plotH;
                    const x = startX + sIdx * (singleBarW + 3);
                    const y = padTop + plotH - barH;
                    if (barH > 0) {
                        ctx.fillStyle = seriesList[sIdx].color;
                        drawRoundedTopRect(ctx, x, y, singleBarW, barH, Math.min(4, singleBarW / 2));
                    }
                }
                hitTargets.push({ x: slotCenter, halfW: slotW / 2, index: i });
            }
        } else {
            // Smooth area + line for dense daily ranges
            const s = seriesList[0];
            const pts = [];
            for (let i = 0; i < n; i++) {
                const val = Number(s.values[i] || 0);
                const x = n === 1 ? padLeft + plotW / 2 : padLeft + (i / (n - 1)) * plotW;
                const y = padTop + plotH - (val / yMax) * plotH;
                pts.push({ x, y, val });
                hitTargets.push({ x, halfW: n === 1 ? plotW / 2 : plotW / (2 * (n - 1)), index: i });
            }

            if (pts.length > 1) {
                const grad = ctx.createLinearGradient(0, padTop, 0, padTop + plotH);
                grad.addColorStop(0, hexToRgba(s.color, 0.25));
                grad.addColorStop(1, hexToRgba(s.color, 0.02));

                ctx.beginPath();
                ctx.moveTo(pts[0].x, padTop + plotH);
                pts.forEach((p) => ctx.lineTo(p.x, p.y));
                ctx.lineTo(pts[pts.length - 1].x, padTop + plotH);
                ctx.closePath();
                ctx.fillStyle = grad;
                ctx.fill();

                ctx.beginPath();
                pts.forEach((p, idx) => (idx === 0 ? ctx.moveTo(p.x, p.y) : ctx.lineTo(p.x, p.y)));
                ctx.strokeStyle = s.color;
                ctx.lineWidth = 2.4;
                ctx.stroke();
            }

            ctx.fillStyle = s.color;
            pts.forEach((p) => {
                ctx.beginPath();
                ctx.arc(p.x, p.y, 3, 0, Math.PI * 2);
                ctx.fill();
            });
        }

        canvas.onmousemove = (ev) => {
            const b = canvas.getBoundingClientRect();
            const mx = ev.clientX - b.left;
            let found = null;
            for (const t of hitTargets) {
                if (Math.abs(mx - t.x) <= t.halfW + 2) {
                    found = t;
                    break;
                }
            }
            if (!found) {
                tooltipEl.style.display = 'none';
                return;
            }
            const rows = seriesList.map((s) =>
                `<div style="display:flex;align-items:center;justify-content:space-between;gap:10px;">
                    <span><span style="display:inline-block;width:7px;height:7px;border-radius:50%;background:${esc(s.color)};margin-left:5px;"></span>${esc(s.label)}</span>
                    <strong>${fmtNum(s.values[found.index], chart.isCurrency)}</strong>
                </div>`
            ).join('');
            tooltipEl.innerHTML = `<div style="font-weight:700;margin-bottom:3px;border-bottom:1px solid rgba(255,255,255,0.16);padding-bottom:2px;">${esc(labels[found.index])}</div>${rows}`;
            tooltipEl.style.display = 'block';
            tooltipEl.style.left = `${Math.min(window.innerWidth - 200, ev.clientX + 12)}px`;
            tooltipEl.style.top = `${Math.max(10, ev.clientY - 40)}px`;
        };

        canvas.onmouseleave = () => {
            tooltipEl.style.display = 'none';
        };
    }

    function niceMax(v) {
        if (v <= 4) return 4;
        const mag = Math.pow(10, Math.floor(Math.log10(v)));
        const norm = v / mag;
        const mult = norm <= 1.2 ? 1.2 : norm <= 2 ? 2 : norm <= 5 ? 5 : 10;
        return Math.ceil(mult * mag);
    }

    function drawRoundedTopRect(ctx, x, y, w, h, r) {
        if (h < r) r = h;
        ctx.beginPath();
        ctx.moveTo(x, y + h);
        ctx.lineTo(x, y + r);
        ctx.quadraticCurveTo(x, y, x + r, y);
        ctx.lineTo(x + w - r, y);
        ctx.quadraticCurveTo(x + w, y, x + w, y + r);
        ctx.lineTo(x + w, y + h);
        ctx.closePath();
        ctx.fill();
    }

    function hexToRgba(hex, alpha) {
        const clean = hex.replace('#', '');
        const bigint = parseInt(clean, 16);
        const r = (bigint >> 16) & 255;
        const g = (bigint >> 8) & 255;
        const b = bigint & 255;
        return `rgba(${r}, ${g}, ${b}, ${alpha})`;
    }

    function renderRecentLogins(items) {
        if (!items.length) {
            loginsEl.innerHTML = '<div class="hn-empty">در این بازه زمانی ورودی ثبت نشده است.</div>';
            return;
        }
        const rows = items.map((item) => `
            <tr>
                <td class="hn-ltr">#${D.toPersianDigits(item.userId)}</td>
                <td><strong>${esc(item.fullName)}</strong></td>
                <td><span class="hn-badge hn-badge--pending">${esc(item.roleLabel)}</span></td>
                <td class="hn-ltr">${esc(item.loggedInJalali)}</td>
            </tr>`).join('');

        loginsEl.innerHTML = `
            <div class="hn-table-wrap">
                <table class="hn-table">
                    <thead>
                        <tr><th>شناسه کاربر</th><th>نام شخص</th><th>نقش</th><th>زمان ورود</th></tr>
                    </thead>
                    <tbody>${rows}</tbody>
                </table>
            </div>`;
    }

    granButtons.forEach((btn) => {
        btn.addEventListener('click', () => {
            setActiveGranularity(btn.dataset.granularity || 'daily');
            loadReports();
        });
    });

    presetButtons.forEach((btn) => {
        btn.addEventListener('click', () => {
            if (fromInput) fromInput.value = btn.dataset.from || '';
            if (toInput) toInput.value = btn.dataset.to || '';
            if (btn.dataset.gran) setActiveGranularity(btn.dataset.gran);
            loadReports();
        });
    });

    applyBtn?.addEventListener('click', loadReports);

    window.addEventListener('resize', () => {
        if (lastData) renderCharts(lastData);
    });

    loadReports();
})();
