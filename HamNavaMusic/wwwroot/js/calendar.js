(() => {
    const canvas = document.getElementById('cal-canvas');
    if (!canvas) return;

    const D = window.HamNavaDashboard;
    const lookupEl = document.getElementById('cal-lookup-data');
    const lookup = lookupEl ? JSON.parse(lookupEl.textContent || '{}') : { teachers: [], students: [], instruments: [], rooms: [] };

    const canManage = canvas.dataset.canManage === 'true';
    const userRole = canvas.dataset.role;

    let currentView = canvas.dataset.initialView || 'week';
    let anchorJalali = canvas.dataset.initialDate || canvas.dataset.today;
    let todayJalali = canvas.dataset.today;
    let currentData = null;
    let draggedEvent = null;

    const periodTitle = document.getElementById('cal-period-title');
    const jumpInput = document.getElementById('cal-jump-date');

    function statusClass(ev) {
        if (ev.bookingStatus === 1) return 'hn-event-card--open';
        switch (ev.attendanceStatus) {
            case 1: return 'hn-event-card--present';
            case 2: return 'hn-event-card--auth-abs';
            case 3: return 'hn-event-card--unauth-abs';
            case 4: return 'hn-event-card--holiday';
            case 5: return 'hn-event-card--cancelled';
            default: return 'hn-event-card--pending';
        }
    }

    function statusBadgeClass(ev) {
        if (ev.bookingStatus === 1) return 'hn-badge--open';
        switch (ev.attendanceStatus) {
            case 1: return 'hn-badge--present';
            case 2: return 'hn-badge--auth-abs';
            case 3: return 'hn-badge--unauth-abs';
            case 4: return 'hn-badge--holiday';
            case 5: return 'hn-badge--cancelled';
            default: return 'hn-badge--pending';
        }
    }

    function shiftJalaliNaive(jalaliStr, deltaDays) {
        if (currentView === 'month') {
            const parts = D.toEnglishDigits(jalaliStr).split('/').map(Number);
            let y = parts[0], m = parts[1];
            const step = deltaDays > 0 ? 1 : -1;
            m += step;
            if (m > 12) { m = 1; y += 1; }
            if (m < 1) { m = 12; y -= 1; }
            return `${String(y).padStart(4, '0')}/${String(m).padStart(2, '0')}/01`;
        }
        const anchorDay = currentData?.days?.find((d) => d.jalaliDate === jalaliStr) || currentData?.days?.[0];
        const baseGregorian = anchorDay?.gregorianDate || currentData?.anchorGregorian;
        if (!baseGregorian) return jalaliStr;
        const g = new Date(baseGregorian + 'T12:00:00Z');
        g.setUTCDate(g.getUTCDate() + deltaDays);
        return gregorianToJalaliApproximateViaServer(g.toISOString().slice(0, 10));
    }

    function gregorianToJalaliApproximateViaServer(isoDate) {
        // Convert Gregorian YYYY-MM-DD to Jalali using Intl Persian calendar (accurate in modern browsers)
        const parts = new Intl.DateTimeFormat('en-u-ca-persian', { year: 'numeric', month: '2-digit', day: '2-digit' })
            .formatToParts(new Date(isoDate + 'T12:00:00Z'));
        const y = parts.find((p) => p.type === 'year')?.value || '1405';
        const m = parts.find((p) => p.type === 'month')?.value || '01';
        const d = parts.find((p) => p.type === 'day')?.value || '01';
        return `${y}/${m}/${d}`;
    }

    async function loadCalendar() {
        const params = new URLSearchParams({
            view: currentView,
            jalaliDate: D.toEnglishDigits(anchorJalali)
        });
        const teacherId = document.getElementById('cal-filter-teacher')?.value;
        const studentId = document.getElementById('cal-filter-student')?.value;
        const instrumentId = document.getElementById('cal-filter-instrument')?.value;
        const status = document.getElementById('cal-filter-status')?.value;

        if (teacherId) params.set('teacherId', teacherId);
        if (studentId) params.set('studentId', studentId);
        if (instrumentId) params.set('instrumentId', instrumentId);
        if (status !== undefined && status !== '') params.set('status', status);

        canvas.innerHTML = '<div class="hn-empty">در حال دریافت برنامه از تقویم جلالی...</div>';

        try {
            const res = await fetch(`/Calendar/GetEvents?${params.toString()}`);
            const data = await res.json();
            if (!res.ok || !data.success) {
                canvas.innerHTML = '<div class="hn-empty">خطا در بارگذاری تقویم.</div>';
                return;
            }
            currentData = data;
            todayJalali = data.todayJalali;
            if (periodTitle) periodTitle.textContent = D.toPersianDigits(data.periodTitle);
            if (jumpInput) jumpInput.value = data.anchorJalali;
            renderCalendar(data);
        } catch {
            canvas.innerHTML = '<div class="hn-empty">خطای شبکه در دریافت اطلاعات تقویم.</div>';
        }
    }

    function createEventCard(ev) {
        const card = document.createElement('div');
        card.className = `hn-event-card ${statusClass(ev)}`;
        if (canManage && ev.canReschedule) {
            card.setAttribute('draggable', 'true');
        }
        card.dataset.sessionId = ev.id;

        const studentLabel = ev.studentName ? ev.studentName : 'کلاس خالی (بدون هنرجو)';
        const makeupTag = ev.sessionType === 2 ? `<span class="hn-badge hn-badge--makeup" style="font-size:0.65rem;">جبرانی</span>` : '';

        card.innerHTML = `
            <div style="display:flex; justify-content:space-between; align-items:center; gap:4px; margin-bottom:4px;">
                <strong style="color:var(--hn-espresso);">${ev.startTimeFa} - ${ev.endTimeFa}</strong>
                ${makeupTag}
            </div>
            <div style="font-weight:700; font-size:0.82rem; margin-bottom:2px;">${studentLabel}</div>
            <div style="color:var(--hn-text-muted); font-size:0.74rem;">استاد: ${ev.teacherName}</div>
            <div style="color:var(--hn-text-muted); font-size:0.72rem;">${ev.instrumentName || '—'} ${ev.roomName ? '• ' + ev.roomName : ''}</div>
            <div style="margin-top:5px;">
                <span class="hn-badge ${statusBadgeClass(ev)}" style="font-size:0.68rem;">
                    ${ev.bookingStatus === 1 ? 'کلاس خالی' : ev.attendanceStatusLabel}
                </span>
            </div>
        `;

        card.addEventListener('click', () => openSessionModal(ev.id));

        if (canManage && ev.canReschedule) {
            card.addEventListener('dragstart', (e) => {
                draggedEvent = ev;
                card.classList.add('is-dragging');
                e.dataTransfer?.setData('text/plain', String(ev.id));
            });
            card.addEventListener('dragend', () => {
                card.classList.remove('is-dragging');
            });
        }

        return card;
    }

    function attachDropTarget(el, targetJalaliDate) {
        if (!canManage) return;
        el.addEventListener('dragover', (e) => {
            if (!draggedEvent) return;
            e.preventDefault();
            el.classList.add('is-drop-target');
        });
        el.addEventListener('dragleave', () => {
            el.classList.remove('is-drop-target');
        });
        el.addEventListener('drop', (e) => {
            e.preventDefault();
            el.classList.remove('is-drop-target');
            if (!draggedEvent) return;
            const ev = draggedEvent;
            draggedEvent = null;
            openRescheduleConfirmModal(ev, targetJalaliDate);
        });
    }

    function renderCalendar(data) {
        canvas.innerHTML = '';

        if (currentView === 'list') {
            if (!data.events || data.events.length === 0) {
                canvas.innerHTML = '<div class="hn-empty">در این بازه زمانی کلاسی یافت نشد.</div>';
                return;
            }
            const wrap = document.createElement('div');
            wrap.className = 'hn-table-wrap';
            const table = document.createElement('table');
            table.className = 'hn-table';
            table.innerHTML = `
                <thead>
                    <tr>
                        <th>تاریخ جلالی</th><th>روز</th><th>ساعت</th><th>مدت</th>
                        <th>هنرجو</th><th>استاد</th><th>ساز</th><th>وضعیت</th><th>عملیات</th>
                    </tr>
                </thead>
                <tbody></tbody>
            `;
            const tbody = table.querySelector('tbody');
            data.events.forEach((ev) => {
                const tr = document.createElement('tr');
                tr.innerHTML = `
                    <td><strong>${ev.jalaliDateFa}</strong></td>
                    <td>${ev.dayOfWeekName}</td>
                    <td>${ev.startTimeFa} - ${ev.endTimeFa}</td>
                    <td>${ev.durationMinutesFa} دقیقه</td>
                    <td>${ev.studentName || 'کلاس خالی'}</td>
                    <td>${ev.teacherName}</td>
                    <td>${ev.instrumentName || '—'}</td>
                    <td><span class="hn-badge ${statusBadgeClass(ev)}">${ev.bookingStatus === 1 ? 'کلاس خالی' : ev.attendanceStatusLabel}</span></td>
                    <td><button type="button" class="hn-btn hn-btn-outline hn-btn-sm">جزئیات</button></td>
                `;
                tr.querySelector('button').addEventListener('click', () => openSessionModal(ev.id));
                tbody.appendChild(tr);
            });
            wrap.appendChild(table);
            canvas.appendChild(wrap);
            return;
        }

        if (currentView === 'day') {
            const day = data.days && data.days[0];
            const dayEvents = day ? data.events.filter((e) => e.jalaliDate === day.jalaliDate) : [];
            if (!day || dayEvents.length === 0) {
                canvas.innerHTML = '<div class="hn-empty">کلاسی برای این روز ثبت نشده است.</div>';
                return;
            }
            const col = document.createElement('div');
            col.className = `hn-cal-day-col ${day.isToday ? 'is-today' : ''}`;
            col.innerHTML = `
                <div class="hn-cal-day-head">
                    <span>${day.dayOfWeekName} — ${day.jalaliDateFa}</span>
                    <span>${D.toPersianDigits(dayEvents.length)} جلسه</span>
                </div>
                <div class="hn-cal-day-body"></div>
            `;
            const body = col.querySelector('.hn-cal-day-body');
            dayEvents.forEach((ev) => body.appendChild(createEventCard(ev)));
            attachDropTarget(col, day.jalaliDate);
            canvas.appendChild(col);
            return;
        }

        if (currentView === 'week') {
            const nonEmptyDays = (data.days || []).filter((day) =>
                data.events.some((e) => e.jalaliDate === day.jalaliDate)
            );
            if (nonEmptyDays.length === 0) {
                canvas.innerHTML = '<div class="hn-empty">در این هفته کلاسی یافت نشد.</div>';
                return;
            }
            const grid = document.createElement('div');
            grid.className = 'hn-cal-grid-week';
            nonEmptyDays.forEach((day) => {
                const col = document.createElement('div');
                col.className = `hn-cal-day-col ${day.isToday ? 'is-today' : ''}`;
                col.innerHTML = `
                    <div class="hn-cal-day-head">
                        <span>${day.dayOfWeekName}</span>
                        <span>${day.dayNumberFa} ${day.monthName}</span>
                    </div>
                    <div class="hn-cal-day-body"></div>
                `;
                const body = col.querySelector('.hn-cal-day-body');
                const dayEvents = data.events.filter((e) => e.jalaliDate === day.jalaliDate);
                dayEvents.forEach((ev) => body.appendChild(createEventCard(ev)));
                attachDropTarget(col, day.jalaliDate);
                grid.appendChild(col);
            });
            canvas.appendChild(grid);
            return;
        }

        // Month View (only non-empty days)
        const nonEmptyMonthDays = (data.days || []).filter((day) =>
            data.events.some((e) => e.jalaliDate === day.jalaliDate)
        );
        if (nonEmptyMonthDays.length === 0) {
            canvas.innerHTML = '<div class="hn-empty">در این ماه کلاسی یافت نشد.</div>';
            return;
        }
        const monthGrid = document.createElement('div');
        monthGrid.className = 'hn-cal-month-grid';
        nonEmptyMonthDays.forEach((day) => {
            const cell = document.createElement('div');
            cell.className = `hn-cal-month-cell ${day.isCurrentMonth ? '' : 'is-outside'} ${day.isToday ? 'is-today' : ''}`;
            cell.innerHTML = `
                <div style="display:flex; justify-content:space-between; font-size:0.76rem; font-weight:700; color:var(--hn-espresso);">
                    <span>${day.dayNumberFa} ${day.monthName}</span>
                    <span style="font-size:0.68rem; color:var(--hn-text-muted);">${day.dayOfWeekName}</span>
                </div>
                <div class="hn-month-events" style="display:flex; flex-direction:column; gap:4px;"></div>
            `;
            const holder = cell.querySelector('.hn-month-events');
            const dayEvents = data.events.filter((e) => e.jalaliDate === day.jalaliDate);
            dayEvents.forEach((ev) => holder.appendChild(createEventCard(ev)));
            attachDropTarget(cell, day.jalaliDate);
            monthGrid.appendChild(cell);
        });
        canvas.appendChild(monthGrid);
    }

    function openRescheduleConfirmModal(ev, targetJalaliDate) {
        const roomOptions = (lookup.rooms || []).map((r) =>
            `<option value="${r.id}" ${ev.roomId === r.id ? 'selected' : ''}>${r.name}</option>`
        ).join('');

        D.openModal('تأیید جابه‌جایی جلسه (Drag & Drop)', `
            <div style="font-size:0.86rem; margin-bottom:14px; padding:10px; border-radius:10px; background:var(--hn-surface-muted);">
                <strong>${ev.studentName || 'کلاس خالی'}</strong> — استاد ${ev.teacherName}<br/>
                زمان فعلی: ${ev.jalaliDateFa} ساعت ${ev.startTimeFa} تا ${ev.endTimeFa} (${D.toPersianDigits(ev.durationMinutes)} دقیقه)
            </div>
            <form id="cal-dnd-form">
                <div class="hn-form-grid">
                    <div class="hn-field">
                        <label class="hn-label">تاریخ جلالی مقصد</label>
                        <input id="dnd-date" class="hn-input hn-ltr" value="${targetJalaliDate}" required />
                    </div>
                    <div class="hn-field">
                        <label class="hn-label">ساعت شروع جدید (مدت حفظ می‌شود)</label>
                        <input id="dnd-time" type="time" class="hn-input hn-ltr" value="${ev.startTime}" required />
                    </div>
                    <div class="hn-field">
                        <label class="hn-label">اتاق</label>
                        <select id="dnd-room" class="hn-select">
                            <option value="">بدون تغییر / پیش‌فرض</option>
                            ${roomOptions}
                        </select>
                    </div>
                    <div class="hn-field">
                        <label class="hn-label">دلیل جابه‌جایی</label>
                        <input id="dnd-reason" class="hn-input" placeholder="تغییر زمان در تقویم" />
                    </div>
                </div>
                <div style="display:flex; gap:10px; margin-top:16px;">
                    <button type="submit" class="hn-btn hn-btn-primary">تأیید و ثبت انتقال</button>
                    <button type="button" class="hn-btn hn-btn-outline" id="dnd-cancel">انصراف</button>
                </div>
            </form>
        `);

        document.getElementById('dnd-cancel')?.addEventListener('click', () => {
            D.closeModal();
            loadCalendar();
        });

        document.getElementById('cal-dnd-form')?.addEventListener('submit', async (e) => {
            e.preventDefault();
            const payload = {
                sessionId: ev.id,
                targetJalaliDate: document.getElementById('dnd-date').value,
                targetStartTime: document.getElementById('dnd-time').value,
                targetRoomId: document.getElementById('dnd-room').value ? Number(document.getElementById('dnd-room').value) : null,
                reason: document.getElementById('dnd-reason').value
            };
            const res = await D.postJson('/Calendar/Reschedule', payload);
            if (!res.success) {
                D.showToast(res.message, 'error');
                // Revert visual card state by reloading calendar
                loadCalendar();
                return;
            }
            D.showToast(res.message, 'success');
            D.closeModal();
            loadCalendar();
        });
    }

    async function openSessionModal(sessionId) {
        D.openModal('جزئیات جلسه', '<div class="hn-empty">در حال بارگذاری اطلاعات جلسه...</div>');
        const res = await fetch(`/Calendar/GetSessionDetails?id=${sessionId}`);
        const data = await res.json().catch(() => null);
        if (!res.ok || !data?.success) {
            D.openModal('خطا', `<p>${data?.message || 'دسترسی غیرمجاز یا جلسه یافت نشد.'}</p>`);
            return;
        }

        const s = data.session;
        const historyHtml = (data.history || []).length === 0
            ? '<p style="font-size:0.80rem; color:var(--hn-text-muted);">تغییری در حضور و غیاب این جلسه ثبت نشده است.</p>'
            : `<ul style="font-size:0.78rem; padding-right:18px; display:flex; flex-direction:column; gap:6px;">
                ${data.history.map((h) => `<li><strong>${h.previousStatusLabel} ← ${h.newStatusLabel}</strong> توسط ${h.changedByName} (${h.changedByRoleLabel}) در ${h.changedAtJalali}${h.reason ? ' — ' + h.reason : ''}</li>`).join('')}
               </ul>`;

        let actionsHtml = '';
        if (canManage && s.canEditAttendance) {
            const studentOptions = (lookup.students || []).map((st) => `<option value="${st.id}">${st.name}</option>`).join('');
            actionsHtml = `
                <div style="margin-top:16px; padding-top:14px; border-top:1px solid var(--hn-border); display:flex; flex-wrap:wrap; gap:8px;">
                    <a href="/Attendance?scope=all" class="hn-btn hn-btn-primary hn-btn-sm">ثبت / اصلاح حضور و غیاب</a>
                    ${s.canReschedule ? `<button type="button" class="hn-btn hn-btn-outline hn-btn-sm" id="modal-resched-btn">جابه‌جایی زمان</button>` : ''}
                    ${s.studentId && s.canReschedule ? `<button type="button" class="hn-btn hn-btn-danger hn-btn-sm" id="modal-remove-stu-btn">خروج هنرجو از این نوبت</button>` : ''}
                </div>
                ${!s.studentId ? `
                    <div style="margin-top:14px; padding:12px; border-radius:12px; background:var(--hn-surface-muted);">
                        <div style="font-weight:700; font-size:0.84rem; margin-bottom:8px;">افزودن هنرجو به این کلاس خالی (تک‌نفره)</div>
                        <div style="display:flex; gap:8px; flex-wrap:wrap;">
                            <select id="modal-assign-student-id" class="hn-select" style="flex:1 1 180px;">${studentOptions}</select>
                            <button type="button" class="hn-btn hn-btn-warm hn-btn-sm" id="modal-assign-stu-btn">افزودن هنرجو</button>
                        </div>
                    </div>
                ` : ''}
            `;
        } else if (userRole === 'Student') {
            actionsHtml = `
                <div style="margin-top:16px; display:flex; gap:8px;">
                    <a href="/Requests" class="hn-btn hn-btn-primary hn-btn-sm">درخواست غیبت موجه / تغییر زمان</a>
                </div>
            `;
        }

        D.openModal('جزئیات جلسه کلاس', `
            <div style="display:grid; grid-template-columns:repeat(2, minmax(0, 1fr)); gap:10px; font-size:0.84rem;">
                <div><strong>هنرجو:</strong> ${s.studentName || 'کلاس خالی'}</div>
                <div><strong>استاد:</strong> ${s.teacherName}</div>
                <div><strong>تاریخ:</strong> ${s.dayOfWeekName} ${s.jalaliDate}</div>
                <div><strong>ساعت:</strong> ${s.startTimeFa} تا ${s.endTimeFa}</div>
                <div><strong>ساز:</strong> ${s.instrumentName || '—'}</div>
                <div><strong>اتاق:</strong> ${s.roomName || '—'}</div>
                <div><strong>نوع جلسه:</strong> ${s.sessionTypeLabel}</div>
                <div><strong>وضعیت حضور:</strong> ${s.attendanceStatusLabel}</div>
            </div>
            ${actionsHtml}
            <div style="margin-top:16px; padding-top:12px; border-top:1px solid var(--hn-border);">
                <div style="font-weight:700; font-size:0.84rem; margin-bottom:6px;">تاریخچه تغییرات حضور و غیاب</div>
                ${historyHtml}
            </div>
        `);

        document.getElementById('modal-resched-btn')?.addEventListener('click', () => {
            openRescheduleConfirmModal({
                id: s.id,
                studentName: s.studentName,
                teacherName: s.teacherName,
                jalaliDateFa: s.jalaliDate,
                startTime: s.startTime,
                startTimeFa: s.startTimeFa,
                endTimeFa: s.endTimeFa,
                durationMinutes: s.durationMinutes,
                roomId: s.roomId
            }, s.jalaliDateEn);
        });

        document.getElementById('modal-assign-stu-btn')?.addEventListener('click', async () => {
            const stuId = Number(document.getElementById('modal-assign-student-id').value);
            const r = await D.postJson('/Calendar/AssignStudent', { sessionId: s.id, studentId: stuId });
            D.showToast(r.message, r.success ? 'success' : 'error');
            if (r.success) { D.closeModal(); loadCalendar(); }
        });

        document.getElementById('modal-remove-stu-btn')?.addEventListener('click', async () => {
            const r = await D.postJson('/Calendar/RemoveStudent', { sessionId: s.id, reason: 'آزادسازی کلاس از تقویم' });
            D.showToast(r.message, r.success ? 'success' : 'error');
            if (r.success) { D.closeModal(); loadCalendar(); }
        });
    }

    // Create Weekly Availability Slots Modal (Multiple intervals per weekday)
    document.getElementById('cal-create-open-btn')?.addEventListener('click', () => {
        const teacherOpts = (lookup.teachers || []).map((t) => `<option value="${t.id ?? t.Id}">${t.name ?? t.Name}</option>`).join('');
        const roomOpts = (lookup.rooms || []).map((r) => `<option value="${r.id ?? r.Id}">${r.name ?? r.Name}</option>`).join('');

        function createIntervalRow(startVal = '14:00', endVal = '18:00', durVal = 45) {
            const row = document.createElement('div');
            row.className = 'hn-cal-interval-row';
            row.style.cssText = 'display:grid; grid-template-columns:repeat(4, minmax(0, 1fr)) auto; gap:8px; align-items:end; padding:10px; border:1px solid var(--hn-border); border-radius:10px; margin-bottom:8px; background:var(--hn-surface-muted);';
            row.innerHTML = `
                <div class="hn-field">
                    <label class="hn-label">ساعت شروع</label>
                    <input type="time" class="hn-input hn-ltr js-int-start" value="${startVal}" required />
                </div>
                <div class="hn-field">
                    <label class="hn-label">ساعت پایان</label>
                    <input type="time" class="hn-input hn-ltr js-int-end" value="${endVal}" required />
                </div>
                <div class="hn-field">
                    <label class="hn-label">تقسیم‌بندی (دقیقه)</label>
                    <input type="number" class="hn-input hn-ltr js-int-dur" value="${durVal}" min="15" max="180" step="5" required />
                </div>
                <div class="hn-field">
                    <label class="hn-label">اتاق</label>
                    <select class="hn-select js-int-room">${roomOpts}</select>
                </div>
                <button type="button" class="hn-btn hn-btn-danger hn-btn-sm js-remove-interval" title="حذف بازه">حذف</button>
            `;
            row.querySelector('.js-remove-interval')?.addEventListener('click', () => {
                const container = document.getElementById('cal-intervals-list');
                if (container && container.children.length > 1) {
                    row.remove();
                } else {
                    D.showToast('حداقل یک بازه زمانی باید وجود داشته باشد.', 'error');
                }
            });
            return row;
        }

        D.openModal('تعریف برنامه هفتگی و بازه‌های زمانی کلاس', `
            <form id="cal-create-open-form">
                <div class="hn-form-grid" style="margin-bottom:12px;">
                    ${userRole === 'Admin' ? `
                        <div class="hn-field">
                            <label class="hn-label">استاد</label>
                            <select id="open-teacher" class="hn-select" required>${teacherOpts}</select>
                        </div>
                    ` : ''}
                    <div class="hn-field">
                        <label class="hn-label">روز هفته</label>
                        <select id="open-weekday" class="hn-select" required>
                            <option value="6">شنبه</option>
                            <option value="0">یکشنبه</option>
                            <option value="1">دوشنبه</option>
                            <option value="2">سه‌شنبه</option>
                            <option value="3">چهارشنبه</option>
                            <option value="4">پنج‌شنبه</option>
                            <option value="5">جمعه</option>
                        </select>
                    </div>
                    <div class="hn-field">
                        <label class="hn-label">شروع دوره هفتگی (اختیاری)</label>
                        <input id="open-eff-start" class="hn-input hn-ltr" placeholder="${todayJalali}" />
                    </div>
                    <div class="hn-field">
                        <label class="hn-label">پایان دوره هفتگی (اختیاری)</label>
                        <input id="open-eff-end" class="hn-input hn-ltr" placeholder="1405/12/29" />
                    </div>
                </div>

                <div style="display:flex; justify-content:space-between; align-items:center; margin-bottom:8px;">
                    <strong style="font-size:0.88rem; color:var(--hn-espresso);">بازه‌های زمانی این روز</strong>
                    <button type="button" id="cal-add-interval-btn" class="hn-btn hn-btn-outline hn-btn-sm">+ افزودن بازه زمانی دیگر</button>
                </div>

                <div id="cal-intervals-list"></div>

                <div style="margin-top:16px;">
                    <button type="submit" class="hn-btn hn-btn-primary">ثبت بازه‌های هفتگی</button>
                </div>
            </form>
        `);

        const intervalsList = document.getElementById('cal-intervals-list');
        intervalsList?.appendChild(createIntervalRow('14:00', '18:00', 45));

        document.getElementById('cal-add-interval-btn')?.addEventListener('click', () => {
            intervalsList?.appendChild(createIntervalRow('18:00', '20:00', 45));
        });

        document.getElementById('cal-create-open-form')?.addEventListener('submit', async (e) => {
            e.preventDefault();
            const rows = Array.from(document.querySelectorAll('.hn-cal-interval-row'));
            const intervals = rows.map((r) => ({
                startTime: r.querySelector('.js-int-start').value,
                endTime: r.querySelector('.js-int-end').value,
                durationMinutes: Number(r.querySelector('.js-int-dur').value),
                roomId: r.querySelector('.js-int-room').value ? Number(r.querySelector('.js-int-room').value) : null
            }));

            const res = await D.postJson('/Availability/SaveRulesBatch', {
                teacherId: document.getElementById('open-teacher')?.value ? Number(document.getElementById('open-teacher').value) : null,
                dayOfWeek: Number(document.getElementById('open-weekday').value),
                effectiveStartJalali: document.getElementById('open-eff-start').value.trim() || null,
                effectiveEndJalali: document.getElementById('open-eff-end').value.trim() || null,
                intervals
            });
            D.showToast(res.message, res.success ? 'success' : 'error');
            if (res.success) { D.closeModal(); loadCalendar(); }
        });
    });

    // View Switcher & Nav
    document.querySelectorAll('[data-cal-view]').forEach((btn) => {
        btn.addEventListener('click', () => {
            document.querySelectorAll('[data-cal-view]').forEach((b) => b.classList.remove('is-active'));
            btn.classList.add('is-active');
            currentView = btn.dataset.calView;
            loadCalendar();
        });
    });

    document.getElementById('cal-prev-btn')?.addEventListener('click', () => {
        const step = currentView === 'day' ? -1 : currentView === 'week' ? -7 : currentView === 'month' ? -30 : -14;
        anchorJalali = shiftJalaliNaive(anchorJalali, step);
        loadCalendar();
    });

    document.getElementById('cal-next-btn')?.addEventListener('click', () => {
        const step = currentView === 'day' ? 1 : currentView === 'week' ? 7 : currentView === 'month' ? 30 : 14;
        anchorJalali = shiftJalaliNaive(anchorJalali, step);
        loadCalendar();
    });

    document.getElementById('cal-today-btn')?.addEventListener('click', () => {
        anchorJalali = todayJalali;
        loadCalendar();
    });

    document.getElementById('cal-jump-btn')?.addEventListener('click', () => {
        if (jumpInput?.value) {
            anchorJalali = jumpInput.value.trim();
            loadCalendar();
        }
    });

    ['cal-filter-teacher', 'cal-filter-student', 'cal-filter-instrument', 'cal-filter-status'].forEach((id) => {
        document.getElementById(id)?.addEventListener('change', loadCalendar);
    });

    loadCalendar();
})();
