(function () {
    var key = 'theme';

    try {
        var saved = localStorage.getItem(key);
        if (saved) document.documentElement.dataset.theme = saved;
    } catch (e) { }

    document.addEventListener('DOMContentLoaded', function () {
        var button = document.getElementById('btnTheme');
        if (!button) return;

        button.addEventListener('click', function () {
            var isDark = getComputedStyle(document.documentElement).getPropertyValue('--bg').trim() === '#14171c';
            var next = isDark ? 'light' : 'dark';

            document.documentElement.dataset.theme = next;
            try { localStorage.setItem(key, next); } catch (e) { }

            document.dispatchEvent(new Event('themechange'));
        });
    });
})();