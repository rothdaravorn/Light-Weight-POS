(function () {
    'use strict';

    const form = document.querySelector('[data-login-form]');
    if (!form) {
        return;
    }

    const refreshButton = form.querySelector('[data-captcha-refresh]');
    const image = form.querySelector('[data-captcha-image]');
    const idInput = form.querySelector('[data-captcha-id]');
    const answerInput = form.querySelector('input[name="CaptchaAnswer"]');

    if (!refreshButton || !image || !idInput) {
        return;
    }

    let busy = false;

    async function refreshCaptcha() {
        if (busy) {
            return;
        }
        busy = true;
        refreshButton.disabled = true;
        try {
            const response = await fetch('/Account/Captcha', {
                headers: { 'Accept': 'application/json' },
                credentials: 'same-origin'
            });
            if (!response.ok) {
                return;
            }
            const data = await response.json();
            if (data && typeof data.id === 'string' && typeof data.image === 'string') {
                idInput.value = data.id;
                image.src = data.image;
                if (answerInput) {
                    answerInput.value = '';
                    answerInput.focus();
                }
            }
        } catch (error) {
            // Keep the current challenge; the user can still try it.
        } finally {
            busy = false;
            refreshButton.disabled = false;
        }
    }

    refreshButton.addEventListener('click', refreshCaptcha);
})();
