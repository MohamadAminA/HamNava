(() => {
    const canvas = document.getElementById('cal-canvas');
    if (!canvas) return;

    const D = window.HamNavaDashboard;
    const lookupEl = document.getElementById('cal-lookup-data');
    const lookup = lookupEl ? JSON.parse(lookupEl.textContent || '{}') : { teachers: [], students: [], instruments: [], rooms: [] };

    const canManage = canvas.dataset.canManage === 'true';
    const userRole = canvas.dataset.role;
    const todayJalali = canvas.dataset.today || '';

    const PX_PER_MINUTE = 2.0;

    let currentView = canvas.dataset.initialView === 'day' || canvas.dataset.initialView === 'list'
        ? canvas.dataset.initialView
        : 'week';
    let selectedDayOfWeek = 6; // Default Saturday
    let currentData = null;
    let draggedLesson = null;

    const daySelector = document.getElementById('cal-day-selector');
    if (daySelector) {
        daySelector.value = String(selectedDayOfWeek);
        daySelector.style.display = currentView === 'day' ? '' : 'none';
    }

    function timeToMinutes(hhmm) {
        if (!hhmm) return 0;
        const [h, m] = hhmm.split(':').map(Number);
        return (h * 60) + m;
    }

    function minutesToTime(totalMins) {
        const clamped = Math.max(0, Math.min(23 * 60 + 55, Math.round(totalMins)));
        const h = Math.floor(clamped / 60);
        const m = clamped % 60;
        return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`;
    }

    function statusClass(ev) {
        switch (ev.latestAttendanceStatus) {
            case 1: return 'hn-event-card--present';
            case 2: return 'hn-event-card--auth-abs';
            case 3: return 'hn-event-card--unauth-abs';
            case 4: return 'hn-event-card--holiday';
            case 5: return 'hn-event-card--cancelled';
            default: return 'hn-event-card--pending';
        }
    }

    function statusBadgeClass(ev) {
        switch (ev.latestAttendanceStatus) {
            case 1: return 'hn-badge--present';
            case 2: return 'hn-badge--auth-abs';
            case 3: return 'hn-badge--unauth-abs';
            case 4: return 'hn-badge--holiday';
            case 5: return 'hn-badge--cancelled';
            default: return 'hn-badge--pending';
        }
    }

    async function loadCalendar() {
        const params = new URLSearchParams();
        const teacherId = document.getElementById('cal-filter-teacher')?.value;
        const studentId = document.getElementById('cal-filter-student')?.value;
        const instrumentId = document.getElementById('cal-filter-instrument')?.value;

        if (teacherId) params.set('teacherId', teacherId);
        if (studentId) params.set('studentId', studentId);
        if (instrumentId) params.set('instrumentId', instrumentId);

        canvas.innerHTML = '<div class="hn-empty">در حال بارگذاری برنامه هفتگی اساتید و هنرجویان...</div>';

        try {
            const res = await fetch(`/Calendar/GetWeeklyBoard?${params.toString()}`);
            const data = await res.json();
            if (!res.ok || !data.success) {
                canvas.innerHTML = '<div class="hn-empty">خطا در بارگذاری تقویم هفتگی.</div>';
                return;
            }
            currentData = data;
            renderCalendar(data);
        } catch {
            canvas.innerHTML = '<div class="hn-empty">خطای شبکه در دریافت اطلاعات تقویم.</div>';
        }
    }

    function filterLessonsByStatus(lessons) {
        const statusVal = document.getElementById('cal-filter-status')?.value;
        if (statusVal === undefined || statusVal === '') return lessons;
        const target = Number(statusVal);
        return lessons.filter((l) => l.latestAttendanceStatus === target);
    }

    function createLessonCard(ev, blockStartMinutes, isTimeline) {
        const card = document.createElement('div');
        card.className = `hn-event-card ${isTimeline ? 'hn-event-card--timeline ' : ''}${statusClass(ev)}`;
        if (canManage && ev.canManage) {
            card.setAttribute('draggable', 'true');
        }
        card.dataset.weeklyScheduleId = ev.weeklyScheduleId;

        if (isTimeline && blockStartMinutes !== null) {
            const startMins = timeToMinutes(ev.startTime);
            const offsetMins = Math.max(0, startMins - blockStartMinutes);
            const topPx = offsetMins * PX_PER_MINUTE;
            const heightPx = Math.max(66, ev.durationMinutes * PX_PER_MINUTE);
            card.style.top = `${topPx}px`;
            card.style.height = `${heightPx}px`;
        }

        // Top: Start time | Middle: Student & details | Bottom: End time
        card.innerHTML = `
            <div class="hn-ev-top">
                <strong style="color:var(--hn-espresso);">${ev.startTimeFa}</strong>
                <span class="hn-badge ${statusBadgeClass(ev)}" style="font-size:0.64rem; padding:1px 6px;">${ev.latestAttendanceStatusLabel}</span>
            </div>
            <div class="hn-ev-mid">
                <div style="font-weight:700; font-size:0.79rem; white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">${ev.studentName}</div>
                <div style="color:var(--hn-text-muted); font-size:0.70rem; white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">
                    ${ev.instrumentName || '—'}${ev.roomName ? ' • ' + ev.roomName : ''}
                </div>
            </div>
            <div class="hn-ev-bottom">
                <span style="color:var(--hn-espresso); font-weight:600;">${ev.endTimeFa}</span>
                <span style="color:var(--hn-text-muted); font-size:0.66rem;">${ev.durationMinutesFa} دق</span>
            </div>
        `;

        card.addEventListener('click', (e) => {
            e.stopPropagation();
            openLessonModal(ev);
        });

        if (canManage && ev.canManage) {
            card.addEventListener('dragstart', (e) => {
                draggedLesson = ev;
                card.classList.add('is-dragging');
                e.dataTransfer?.setData('text/plain', String(ev.weeklyScheduleId));
            });
            card.addEventListener('dragend', () => {
                card.classList.remove('is-dragging');
                document.querySelectorAll('.is-drop-target, .is-drop-invalid').forEach((el) => {
                    el.classList.remove('is-drop-target', 'is-drop-invalid');
                });
            });
        }

        return card;
    }

    function attachBlockDropTarget(blockEl, timelineEl, block) {
        if (!canManage) return;

        blockEl.addEventListener('dragover', (e) => {
            if (!draggedLesson) return;
            e.preventDefault();
            const isSameTeacher = draggedLesson.teacherId === block.teacherId;
            if (isSameTeacher && block.isActive) {
                blockEl.classList.add('is-drop-target');
                blockEl.classList.remove('is-drop-invalid');
            } else {
                blockEl.classList.add('is-drop-invalid');
                blockEl.classList.remove('is-drop-target');
            }
        });

        blockEl.addEventListener('dragleave', () => {
            blockEl.classList.remove('is-drop-target', 'is-drop-invalid');
        });

        blockEl.addEventListener('drop', (e) => {
            e.preventDefault();
            blockEl.classList.remove('is-drop-target', 'is-drop-invalid');
            if (!draggedLesson) return;

            const ev = draggedLesson;
            draggedLesson = null;

            if (ev.teacherId !== block.teacherId) {
                D.showToast('امکان جابه‌جایی هنرجو به بازه حضور استاد دیگر از این طریق وجود ندارد.', 'error');
                return;
            }
            if (!block.isActive) {
                D.showToast('این بازه حضور استاد غیرفعال است و امکان ثبت کلاس در آن وجود ندارد.', 'error');
                return;
            }

            const rect = timelineEl.getBoundingClientRect();
            const offsetY = Math.max(0, e.clientY - rect.top);
            const blockStartMins = timeToMinutes(block.startTime);
            const blockEndMins = timeToMinutes(block.endTime);

            if (blockEndMins - blockStartMins < ev.durationMinutes) {
                D.showToast('مدت زمان کلاس از کل طول این بازه حضور بیشتر است.', 'error');
                return;
            }

            const rawMinutes = blockStartMins + (offsetY / PX_PER_MINUTE);
            const snapped = Math.round(rawMinutes / 5) * 5;
            const maxStart = blockEndMins - ev.durationMinutes;
            const targetStartMins = Math.max(blockStartMins, Math.min(maxStart, snapped));
            const targetStartTime = minutesToTime(targetStartMins);

            openMoveWeeklyModal(ev, block.dayOfWeek, targetStartTime, block.roomId);
        });
    }

    function createAvailabilityBlockElement(block) {
        const blockEl = document.createElement('div');
        blockEl.className = `hn-avail-block ${block.isActive ? '' : 'is-inactive'}`;

        const filteredLessons = filterLessonsByStatus(block.lessons || []);
        const statusBadge = block.isActive
            ? '<span class="hn-badge hn-badge--open" style="font-size:0.65rem;">فعال</span>'
            : '<span class="hn-badge hn-badge--cancelled" style="font-size:0.65rem;">غیرفعال</span>';

        blockEl.innerHTML = `
            <div class="hn-avail-head">
                <div class="hn-avail-head-top">
                    <strong style="color:var(--hn-espresso); font-size:0.80rem;">استاد ${block.teacherName}</strong>
                    ${statusBadge}
                </div>
                <div class="hn-avail-meta">
                    <span>${block.startTimeFa} تا ${block.endTimeFa}</span>
                    <span>(${block.durationMinutesFa} دقیقه)</span>
                    ${block.roomName ? `<span>• ${block.roomName}</span>` : ''}
                    <span>• ${D.toPersianDigits(filteredLessons.length)} کلاس</span>
                </div>
            </div>
            <div class="hn-avail-timeline"></div>
        `;

        const timelineEl = blockEl.querySelector('.hn-avail-timeline');
        const blockStartMins = timeToMinutes(block.startTime);
        const totalHeight = Math.max(96, block.durationMinutes * PX_PER_MINUTE);
        timelineEl.style.height = `${totalHeight}px`;

        if (filteredLessons.length === 0) {
            const emptyHint = document.createElement('div');
            emptyHint.style.cssText = 'position:absolute; inset:0; display:flex; align-items:center; justify-content:center; font-size:0.72rem; color:var(--hn-text-muted); pointer-events:none;';
            emptyHint.textContent = block.isActive ? 'ظرفیت آزاد برای رزرو' : 'بازه غیرفعال';
            timelineEl.appendChild(emptyHint);
        } else {
            filteredLessons.forEach((ev) => {
                timelineEl.appendChild(createLessonCard(ev, blockStartMins, true));
            });
        }

        attachBlockDropTarget(blockEl, timelineEl, block);
        return blockEl;
    }

    function renderDayColumn(day) {
        const col = document.createElement('div');
        col.className = 'hn-cal-day-col';

        const blocks = day.availabilityBlocks || [];
        const unmatched = filterLessonsByStatus(day.unmatchedLessons || []);
        const totalLessons = blocks.reduce((acc, b) => acc + filterLessonsByStatus(b.lessons || []).length, 0) + unmatched.length;

        col.innerHTML = `
            <div class="hn-cal-day-head">
                <span>${day.dayOfWeekName}</span>
                <span style="font-size:0.72rem; color:var(--hn-text-muted);">${D.toPersianDigits(totalLessons)} کلاس</span>
            </div>
            <div class="hn-cal-day-body"></div>
        `;

        const body = col.querySelector('.hn-cal-day-body');

        if (blocks.length === 0 && unmatched.length === 0) {
            const empty = document.createElement('div');
            empty.style.cssText = 'font-size:0.75rem; color:var(--hn-text-muted); text-align:center; padding:22px 6px;';
            empty.textContent = 'برنامه حضوری ثبت نشده است';
            body.appendChild(empty);
            return col;
        }

        blocks.forEach((b) => body.appendChild(createAvailabilityBlockElement(b)));

        if (unmatched.length > 0) {
            const extraWrap = document.createElement('div');
            extraWrap.style.cssText = 'margin-top:6px; display:flex; flex-direction:column; gap:6px;';
            unmatched.forEach((ev) => extraWrap.appendChild(createLessonCard(ev, null, false)));
            body.appendChild(extraWrap);
        }

        return col;
    }

    function renderCalendar(data) {
        canvas.innerHTML = '';
        const days = data.days || [];

        if (currentView === 'list') {
            const allLessons = [];
            days.forEach((d) => {
                (d.availabilityBlocks || []).forEach((b) => {
                    filterLessonsByStatus(b.lessons || []).forEach((l) => allLessons.push(l));
                });
                filterLessonsByStatus(d.unmatchedLessons || []).forEach((l) => allLessons.push(l));
            });

            if (allLessons.length === 0) {
                canvas.innerHTML = '<div class="hn-empty">برنامه هفتگی فعالی یافت نشد.</div>';
                return;
            }

            const wrap = document.createElement('div');
            wrap.className = 'hn-table-wrap';
            const table = document.createElement('table');
            table.className = 'hn-table';
            table.innerHTML = `
                <thead>
                    <tr>
                        <th>روز هفته</th><th>ساعت</th><th>مدت</th>
                        <th>هنرجو</th><th>استاد</th><th>ساز</th><th>اتاق</th><th>وضعیت</th><th>عملیات</th>
                    </tr>
                </thead>
                <tbody></tbody>
            `;
            const tbody = table.querySelector('tbody');
            allLessons.forEach((ev) => {
                const tr = document.createElement('tr');
                tr.innerHTML = `
                    <td><strong>${ev.dayOfWeekName}</strong></td>
                    <td>${ev.startTimeFa} - ${ev.endTimeFa}</td>
                    <td>${ev.durationMinutesFa} دقیقه</td>
                    <td>${ev.studentName}</td>
                    <td>${ev.teacherName}</td>
                    <td>${ev.instrumentName || '—'}</td>
                    <td>${ev.roomName || '—'}</td>
                    <td><span class="hn-badge ${statusBadgeClass(ev)}">${ev.latestAttendanceStatusLabel}</span></td>
                    <td><button type="button" class="hn-btn hn-btn-outline hn-btn-sm">جزئیات</button></td>
                `;
                tr.querySelector('button').addEventListener('click', () => openLessonModal(ev));
                tbody.appendChild(tr);
            });
            wrap.appendChild(table);
            canvas.appendChild(wrap);
            return;
        }

        if (currentView === 'day') {
            const day = days.find((d) => d.dayOfWeek === selectedDayOfWeek) || days[0];
            if (!day) {
                canvas.innerHTML = '<div class="hn-empty">اطلاعاتی برای این روز یافت نشد.</div>';
                return;
            }
            canvas.appendChild(renderDayColumn(day));
            return;
        }

        // Week View (Saturday - Thursday, no Friday)
        const grid = document.createElement('div');
        grid.className = 'hn-cal-grid-week';
        days.forEach((day) => grid.appendChild(renderDayColumn(day)));
        canvas.appendChild(grid);
    }

    function openMoveWeeklyModal(ev, targetDayOfWeek, targetStartTime, targetRoomId) {
        const weekdayOptions = [
            { val: 6, label: 'شنبه' },
            { val: 0, label: 'یکشنبه' },
            { val: 1, label: 'دوشنبه' },
            { val: 2, label: 'سه‌شنبه' },
            { val: 3, label: 'چهارشنبه' },
            { val: 4, label: 'پنج‌شنبه' }
        ].map((w) => `<option value="${w.val}" ${Number(targetDayOfWeek) === w.val ? 'selected' : ''}>${w.label}</option>`).join('');

        const roomOptions = (lookup.rooms || []).map((r) => {
            const rid = r.id ?? r.Id;
            const rname = r.name ?? r.Name;
            const selected = (targetRoomId ?? ev.roomId) === rid ? 'selected' : '';
            return `<option value="${rid}" ${selected}>${rname}</option>`;
        }).join('');

        D.openModal('جابه‌جایی برنامه هفتگی هنرجو', `
            <div style="font-size:0.86rem; margin-bottom:14px; padding:10px; border-radius:10px; background:var(--hn-surface-muted);">
                <strong>${ev.studentName}</strong> — استاد ${ev.teacherName} (${ev.instrumentName})<br/>
                برنامه فعلی: هر هفته <strong>${ev.dayOfWeekName}</strong> ساعت ${ev.startTimeFa} تا ${ev.endTimeFa} (${ev.durationMinutesFa} دقیقه)
            </div>
            <form id="cal-move-weekly-form">
                <div class="hn-form-grid">
                    <div class="hn-field">
                        <label class="hn-label">روز هفته مقصد (بدون جمعه)</label>
                        <select id="move-weekday" class="hn-select" required>${weekdayOptions}</select>
                    </div>
                    <div class="hn-field">
                        <label class="hn-label">ساعت شروع جدید (مدت حفظ می‌شود)</label>
                        <input id="move-time" type="time" class="hn-input hn-ltr" value="${targetStartTime || ev.startTime}" required />
                    </div>
                    <div class="hn-field">
                        <label class="hn-label">اتاق</label>
                        <select id="move-room" class="hn-select">
                            <option value="">پیش‌فرض بازه استاد</option>
                            ${roomOptions}
                        </select>
                    </div>
                    <div class="hn-field">
                        <label class="hn-label">دلیل جابه‌جایی</label>
                        <input id="move-reason" class="hn-input" placeholder="تغییر برنامه هفتگی از تقویم" />
                    </div>
                </div>
                <div style="display:flex; gap:10px; margin-top:16px;">
                    <button type="submit" class="hn-btn hn-btn-primary">تأیید و ذخیره برنامه هفتگی</button>
                    <button type="button" class="hn-btn hn-btn-outline" id="move-cancel">انصراف</button>
                </div>
            </form>
        `);

        document.getElementById('move-cancel')?.addEventListener('click', () => {
            D.closeModal();
            loadCalendar();
        });

        document.getElementById('cal-move-weekly-form')?.addEventListener('submit', async (e) => {
            e.preventDefault();
            const payload = {
                weeklyScheduleId: ev.weeklyScheduleId || 0,
                sessionId: ev.sessionId || null,
                targetDayOfWeek: Number(document.getElementById('move-weekday').value),
                targetStartTime: document.getElementById('move-time').value,
                targetRoomId: document.getElementById('move-room').value ? Number(document.getElementById('move-room').value) : null,
                reason: document.getElementById('move-reason').value
            };
            const res = await D.postJson('/Calendar/MoveWeeklySchedule', payload);
            if (!res.success) {
                D.showToast(res.message, 'error');
                loadCalendar();
                return;
            }
            D.showToast(res.message, 'success');
            D.closeModal();
            loadCalendar();
        });
    }

    function openLessonModal(ev) {
        let actionsHtml = '';
        if (canManage && ev.canManage) {
            actionsHtml = `
                <div style="margin-top:16px; padding-top:14px; border-top:1px solid var(--hn-border); display:flex; flex-wrap:wrap; gap:8px;">
                    <a href="/Attendance?scope=all" class="hn-btn hn-btn-primary hn-btn-sm">ثبت / اصلاح حضور و غیاب</a>
                    <button type="button" class="hn-btn hn-btn-outline hn-btn-sm" id="modal-move-weekly-btn">جابه‌جایی روز و ساعت هفتگی</button>
                </div>
            `;
        } else if (userRole === 'Student') {
            actionsHtml = `
                <div style="margin-top:16px; display:flex; gap:8px;">
                    <a href="/Requests" class="hn-btn hn-btn-primary hn-btn-sm">درخواست غیبت موجه / تغییر زمان</a>
                </div>
            `;
        }

        D.openModal('جزئیات برنامه هفتگی کلاس', `
            <div style="display:grid; grid-template-columns:repeat(2, minmax(0, 1fr)); gap:10px; font-size:0.84rem;">
                <div><strong>هنرجو:</strong> ${ev.studentName}</div>
                <div><strong>استاد:</strong> ${ev.teacherName}</div>
                <div><strong>روز هفته:</strong> هر ${ev.dayOfWeekName}</div>
                <div><strong>ساعت:</strong> ${ev.startTimeFa} تا ${ev.endTimeFa} (${ev.durationMinutesFa} دقیقه)</div>
                <div><strong>ساز:</strong> ${ev.instrumentName || '—'}</div>
                <div><strong>اتاق:</strong> ${ev.roomName || '—'}</div>
                <div><strong>آخرین وضعیت حضور:</strong> <span class="hn-badge ${statusBadgeClass(ev)}">${ev.latestAttendanceStatusLabel}</span></div>
            </div>
            ${actionsHtml}
        `);

        document.getElementById('modal-move-weekly-btn')?.addEventListener('click', () => {
            openMoveWeeklyModal(ev, ev.dayOfWeek, ev.startTime, ev.roomId);
        });
    }

    // Create Weekly Availability Slots Modal (Saturday - Thursday, no Friday)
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

        D.openModal('تعریف بازه حضور هفتگی استاد', `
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

    // View Switcher & Filters
    document.querySelectorAll('[data-cal-view]').forEach((btn) => {
        btn.addEventListener('click', () => {
            document.querySelectorAll('[data-cal-view]').forEach((b) => b.classList.remove('is-active'));
            btn.classList.add('is-active');
            currentView = btn.dataset.calView;
            if (daySelector) {
                daySelector.style.display = currentView === 'day' ? '' : 'none';
            }
            if (currentData) renderCalendar(currentData);
        });
    });

    daySelector?.addEventListener('change', () => {
        selectedDayOfWeek = Number(daySelector.value);
        if (currentData && currentView === 'day') {
            renderCalendar(currentData);
        }
    });

    ['cal-filter-teacher', 'cal-filter-student', 'cal-filter-instrument'].forEach((id) => {
        document.getElementById(id)?.addEventListener('change', loadCalendar);
    });

    document.getElementById('cal-filter-status')?.addEventListener('change', () => {
        if (currentData) renderCalendar(currentData);
    });

    loadCalendar();
})();
