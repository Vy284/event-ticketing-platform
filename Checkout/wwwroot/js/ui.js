/* Ticketly – thông báo dạng toast cho toàn bộ trang.
   - Tự chuyển các thông báo TempData (Success/Info/Error) thành toast.
   - Tự báo toast khi form có lỗi tổng (validation summary).
   - Dùng trong JS khác: Toast.show('Nội dung', 'success' | 'info' | 'error'). */
(function () {
    'use strict';

    var ICON = { success: '✓', info: 'i', error: '!' };
    var DURATION = { success: 4000, info: 5000, error: 8000 };
    var root = null;

    function getRoot() {
        if (root) return root;
        root = document.createElement('div');
        root.className = 'toast-root';
        root.setAttribute('role', 'status');
        root.setAttribute('aria-live', 'polite');
        document.body.appendChild(root);
        return root;
    }

    function show(message, type, ms) {
        if (!message) return null;
        type = ICON[type] ? type : 'info';
        ms = ms || DURATION[type];

        var item = document.createElement('div');
        item.className = 'toast-item toast-' + type;
        if (type === 'error') item.setAttribute('role', 'alert');

        var ico = document.createElement('span');
        ico.className = 'toast-ico';
        ico.setAttribute('aria-hidden', 'true');
        ico.textContent = ICON[type];

        var msg = document.createElement('div');
        msg.className = 'toast-msg';
        msg.textContent = message;               // textContent: không chèn HTML, tránh XSS

        var x = document.createElement('button');
        x.type = 'button';
        x.className = 'toast-x';
        x.setAttribute('aria-label', 'Đóng thông báo');
        x.textContent = '×';

        item.appendChild(ico);
        item.appendChild(msg);
        item.appendChild(x);
        getRoot().appendChild(item);

        var timer = null;
        function close() {
            clearTimeout(timer);
            if (!item.parentNode) return;
            item.classList.add('toast-out');
            setTimeout(function () { if (item.parentNode) item.parentNode.removeChild(item); }, 220);
        }
        function start() { timer = setTimeout(close, ms); }

        x.addEventListener('click', close);
        item.addEventListener('mouseenter', function () { clearTimeout(timer); });
        item.addEventListener('mouseleave', start);
        start();
        return item;
    }

    window.Toast = { show: show };

    function convertFlash() {
        var flashes = document.querySelectorAll('[data-flash]');
        for (var i = 0; i < flashes.length; i++) {
            var el = flashes[i];
            var kind = (el.getAttribute('data-flash') || '').toLowerCase();
            var type = kind === 'success' ? 'success' : kind === 'error' ? 'error' : 'info';
            show((el.textContent || '').trim(), type);
            el.parentNode.removeChild(el);
        }
    }

    function reportValidationSummary() {
        var boxes = document.querySelectorAll('.validation-summary-errors');
        for (var i = 0; i < boxes.length; i++) {
            var lis = boxes[i].querySelectorAll('li');
            var lines = [];
            for (var j = 0; j < lis.length && j < 5; j++) {
                var t = (lis[j].textContent || '').trim();
                if (t) lines.push('• ' + t);
            }
            if (lines.length) {
                show('Vui lòng kiểm tra lại:\n' + lines.join('\n'), 'error');
                boxes[i].scrollIntoView({ block: 'center', behavior: 'smooth' });
            }
        }
    }

    function init() { convertFlash(); reportValidationSummary(); }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
    else init();
})();