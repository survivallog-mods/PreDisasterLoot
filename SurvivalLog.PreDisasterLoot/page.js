(function () {
    if (window.__PdlInstalled) return;
    window.__PdlInstalled = true;

    var TOAST_MS = 3000;
    var TOAST_OUT_MS = 120;
    var BUSY_WATCHDOG_MS = 15000;
    var TEXT_TAIL_TRUNK = '背包和购物车都放不下的，会掉在脚下。';
    var TEXT_TAIL_BAG = '背包装不下的，会掉在脚下。';
    var ICON = 'M19 3H4.99c-1.11 0-1.98.9-1.98 2L3 19c0 1.1.88 2 1.99 2H19c1.1 0 2-.9 2-2V5c0-1.1-.9-2-2-2zm0 12h-4c0 1.66-1.35 3-3 3s-3-1.34-3-3H4.99V5H19v10zm-3-5h-2V7h-4v3H8l4 4 4-4z';

    var CSS = ''
        + '#pdlAsk{position:fixed;top:0;left:0;right:0;bottom:0;z-index:10000;display:none;align-items:center;justify-content:center;background:rgba(0,0,0,0.4);pointer-events:auto;font-family:"Microsoft YaHei","PingFang SC","Noto Sans SC",sans-serif;}'
        + '#pdlAsk .pdl-card{width:430px;max-width:90vw;box-sizing:border-box;background:linear-gradient(168deg,rgba(34,34,36,0.94) 0%,rgba(20,20,22,0.96) 100%);border:1px solid rgba(255,255,255,0.15);border-radius:14px;box-shadow:0 12px 40px rgba(0,0,0,0.5);overflow:hidden;color:#fff;pointer-events:auto;animation:pdl-slide-up .18s ease-out both;}'
        + '@keyframes pdl-slide-up{from{opacity:0;transform:translateY(12px)}to{opacity:1;transform:translateY(0)}}'
        + '#pdlAsk .pdl-header{min-height:54px;display:flex;align-items:center;justify-content:center;padding:0 26px;border-bottom:1px solid rgba(255,255,255,0.08);font-size:18px;font-weight:600;color:#eee;letter-spacing:.5px;}'
        + '#pdlAsk .pdl-body{padding:24px 26px;font-size:15px;color:#ddd;line-height:1.7;text-align:center;}'
        + '#pdlAsk .pdl-buttons{padding:18px 26px;display:flex;justify-content:center;gap:60px;border-top:1px solid rgba(255,255,255,0.05);}'
        + '#pdlAsk .pdl-btn{font-family:inherit;font-size:15px;font-weight:700;height:44px;min-width:124px;padding:0 28px;border-radius:8px;display:flex;align-items:center;justify-content:center;cursor:pointer;transition:all .16s ease;}'
        + '#pdlAsk .pdl-btn-cancel{background:linear-gradient(180deg,rgba(58,58,60,0.9) 0%,rgba(38,38,40,0.92) 100%);border:1px solid rgba(255,255,255,0.18);color:#dde2f0;}'
        + '#pdlAsk .pdl-btn-cancel:hover{filter:brightness(1.12);}'
        + '#pdlAsk .pdl-btn-ok{background:linear-gradient(180deg,#FFD54F 0%,#FFC107 100%);color:#1a1a1a;border:1px solid rgba(255,213,79,0.55);box-shadow:0 0 16px rgba(255,193,7,0.28),inset 0 1px 0 rgba(255,255,255,0.3);}'
        + '#pdlAsk .pdl-btn-ok:hover{filter:brightness(1.06);transform:translateY(-1px);}'
        + '#pdlAsk .pdl-btn:active{transform:translateY(1px);}'
        + '#pdlAsk button:focus-visible,#pdlLootBtn:focus-visible{outline:2px solid currentColor;outline-offset:2px;}'
        + '#pdlLootBtn:disabled{opacity:0.5;filter:none!important;transform:none!important;cursor:default;}'
        + '#pdlToast{position:fixed;top:16vh;left:50%;transform:translateX(-50%);z-index:10001;display:none;box-sizing:border-box;max-width:80vw;padding:10px 18px;background:linear-gradient(168deg,rgba(34,34,36,0.95) 0%,rgba(20,20,22,0.97) 100%);border:1px solid rgba(255,255,255,0.15);border-radius:8px;box-shadow:0 4px 16px rgba(0,0,0,0.5);color:#ddd;font-family:"Microsoft YaHei","PingFang SC","Noto Sans SC",sans-serif;font-size:15px;line-height:1.5;white-space:nowrap;pointer-events:none;opacity:1;transition:opacity 180ms ease;}'
        + '#pdlToast.pdl-toast-out{opacity:0;transition:opacity 120ms ease;}';

    var wrap = null;
    var btn = null;
    var overlay = null;
    var toastTimer = null;
    var toastOutTimer = null;
    var busyTimer = null;
    var lastOn = false;

    function $(id) {
        return overlay ? overlay.querySelector('#' + id) : null;
    }

    function request(kind) {
        window.parent.postMessage({ type: 'PDL_LOOT', data: { kind: kind }, sourcePageId: 'CoreUI0' }, '*');
    }

    function setBusy(on) {
        if (busyTimer) { clearTimeout(busyTimer); busyTimer = null; }
        if (btn) btn.disabled = on;
        if (!on) return;
        busyTimer = setTimeout(function () {
            busyTimer = null;
            if (btn) btn.disabled = false;
        }, BUSY_WATCHDOG_MS);
    }

    function closeAsk() {
        var ask = $('pdlAsk');
        if (!ask) return;
        ask.style.display = 'none';
    }

    function openAsk(hasTrunk, hasReward) {
        ensureOverlay();
        if (!overlay) return;
        $('pdlAskBody').textContent = '将拾取本商店内地上和所有容器中的物品' + (hasReward ? '，并领取家具试用奖励' : '')
            + '（不含需要花钱的商品）。' + (hasTrunk ? TEXT_TAIL_TRUNK : TEXT_TAIL_BAG);
        $('pdlAsk').style.display = 'flex';
    }

    function showToast(text) {
        ensureOverlay();
        if (!overlay) return;
        var t = $('pdlToast');
        t.textContent = text;
        t.classList.remove('pdl-toast-out');
        t.style.display = 'block';
        if (toastTimer) clearTimeout(toastTimer);
        if (toastOutTimer) clearTimeout(toastOutTimer);
        toastTimer = setTimeout(function () {
            t.classList.add('pdl-toast-out');
            toastOutTimer = setTimeout(function () { t.style.display = 'none'; }, TOAST_OUT_MS);
        }, TOAST_MS);
    }

    function resultText(r) {
        var picked = (r.bag | 0) + (r.trunk | 0);
        var dropped = r.dropped | 0;
        var left = r.left | 0;
        var stuck = r.stuck | 0;
        var text = (picked === 0 && dropped === 0) ? '背包已满，物品留在原地' : '拾取 ' + picked + ' 件，掉落 ' + dropped + ' 件';
        if (left > 0) text += '，留在地上 ' + left + ' 件';
        if (stuck > 0) text += '，' + stuck + ' 件无法移动';
        return text;
    }

    function ensureOverlay() {
        if (overlay || !document.body) return;
        overlay = document.createElement('div');
        overlay.id = 'pdlOverlay';
        overlay.innerHTML = ''
            + '<div id="pdlAsk" data-interactive>'
            + '<div class="pdl-card" role="dialog" aria-modal="true" aria-labelledby="pdlAskTitle">'
            + '<div id="pdlAskTitle" class="pdl-header">一键拾取</div>'
            + '<div id="pdlAskBody" class="pdl-body"></div>'
            + '<div class="pdl-buttons">'
            + '<button id="pdlAskCancel" class="pdl-btn pdl-btn-cancel">取消</button>'
            + '<button id="pdlAskOk" class="pdl-btn pdl-btn-ok">确认拾取</button>'
            + '</div></div></div>'
            + '<div id="pdlToast"></div>';
        document.body.appendChild(overlay);
        $('pdlAskCancel').addEventListener('click', function () { closeAsk(); setBusy(false); });
        $('pdlAskOk').addEventListener('click', function () { closeAsk(); request('run'); });
        $('pdlAsk').addEventListener('click', function (ev) {
            if (ev.target !== this) return;
            closeAsk();
            setBusy(false);
        });
    }

    function mount() {
        if (document.getElementById('pdlLootBtn')) return true;
        var host = document.querySelector('.vertical-tools') || document.querySelector('.bottom-left');
        if (!host || !document.body) return false;
        var css = document.createElement('style');
        css.textContent = CSS;
        (document.head || document.documentElement).appendChild(css);
        wrap = document.createElement('div');
        wrap.className = 'tooltip-wrapper';
        wrap.id = 'pdlWrap';
        wrap.style.display = lastOn ? '' : 'none';
        wrap.innerHTML = ''
            + '<button id="pdlLootBtn" class="ui-btn icon-sq interactive-btn" aria-label="一键拾取">'
            + '<svg class="icon-svg" viewBox="0 0 24 24" aria-hidden="true">'
            + '<path d="' + ICON + '"></path>'
            + '</svg>'
            + '</button>'
            + '<div class="btn-tooltip btn-tooltip--right">'
            + '<div class="tip-name">一键拾取</div>'
            + '<div class="tip-desc">拾取本商店地上和容器中的全部免费物品，并领取家具试用奖励</div>'
            + '</div>';
        btn = wrap.getElementsByTagName('button')[0];
        btn.addEventListener('click', function () {
            setBusy(true);
            request('scan');
        });
        host.insertBefore(wrap, host.firstChild);
        return true;
    }

    window.__pdlState = function (s) {
        var on = !!(s && s.on);
        lastOn = on;
        if (s && typeof s.diag === 'string') window.__pdlDiagText = s.diag;
        if (wrap) wrap.style.display = on ? '' : 'none';
        if (!on) closeAsk();
    };

    window.__pdlAsk = function (a) {
        setBusy(false);
        openAsk(!!(a && a.trunk), !!a && (a.reward | 0) > 0);
    };

    window.__pdlResult = function (r) {
        closeAsk();
        setBusy(false);
        showToast(resultText(r || {}));
    };

    window.__pdlToast = function (t) {
        closeAsk();
        setBusy(false);
        showToast(t && t.text ? t.text : '');
    };

    var tries = 0;
    var timer = setInterval(function () {
        if (mount() || ++tries >= 40) clearInterval(timer);
    }, 250);
    mount();
})();
