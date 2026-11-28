mergeInto(LibraryManager.library, {
    BTW_SetVillagePointerCapture: function (enabled) {
        var canvas = Module["canvas"];
        if (!canvas) return;
        var input = canvas.btwInput;
        if (!input) {
            input = canvas.btwInput = {enabled: false, lost: false, locked: false};
            document.addEventListener("pointerlockchange", function () {
                var locked = document.pointerLockElement === canvas;
                if (input.enabled && input.locked && !locked) input.lost = true;
                input.locked = locked;
            });
            canvas.addEventListener("blur", function () {
                if (input.enabled) input.lost = true;
            });
            window.addEventListener("blur", function () {
                if (input.enabled) input.lost = true;
            });
            document.addEventListener("visibilitychange", function () {
                if (input.enabled && document.hidden) input.lost = true;
            });
            canvas.addEventListener("click", function () {
                if (!input.enabled || document.pointerLockElement === canvas ||
                    typeof canvas.requestPointerLock !== "function") return;
                canvas.focus({preventScroll: true});
                var request = canvas.requestPointerLock();
                if (request && typeof request.catch === "function") request.catch(function () {});
            });
        }
        input.enabled = !!enabled;
        input.lost = false;
        input.locked = document.pointerLockElement === canvas;
        if (!enabled && input.locked) document.exitPointerLock();
    },

    BTW_ReadBrowserInputState: function () {
        var canvas = Module["canvas"];
        if (!canvas) return 0;
        var input = canvas.btwInput;
        var state = document.pointerLockElement === canvas ? 1 : 0;
        if (input && input.lost) {
            input.lost = false;
            state |= 2;
        }
        return state;
    }
});
