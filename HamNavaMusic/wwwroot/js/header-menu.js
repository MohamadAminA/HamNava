(() => {
    const toggleBtn = document.getElementById('header-mobile-menu-btn');
    const drawer = document.getElementById('header-mobile-drawer');
    if (!toggleBtn || !drawer) return;

    const closeDrawer = () => {
        drawer.hidden = true;
        toggleBtn.setAttribute('aria-expanded', 'false');
    };

    toggleBtn.addEventListener('click', (e) => {
        e.stopPropagation();
        const isOpening = drawer.hidden;
        drawer.hidden = !isOpening;
        toggleBtn.setAttribute('aria-expanded', isOpening ? 'true' : 'false');
    });

    drawer.querySelectorAll('a').forEach((link) => {
        link.addEventListener('click', closeDrawer);
    });

    document.addEventListener('click', (e) => {
        if (!drawer.hidden && !drawer.contains(e.target) && !toggleBtn.contains(e.target)) {
            closeDrawer();
        }
    });

    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape' && !drawer.hidden) {
            closeDrawer();
            toggleBtn.focus();
        }
    });
})();
