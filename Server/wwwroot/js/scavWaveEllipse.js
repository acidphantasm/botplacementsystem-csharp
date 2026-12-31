export function attach(overlay, editor) {
    const projection = overlay.firstElementChild;
    const shape = projection.firstElementChild;
    const ellipse = shape.querySelector("ellipse");
    const lengthHandle = shape.querySelector("[data-handle=length]");
    const widthHandle = shape.querySelector("[data-handle=width]");
    const rotationHandle = shape.querySelector("[data-handle=rotation]");
    let drag;

    function draw(area) {
        shape.setAttribute("transform", `translate(${area.x} ${area.z}) rotate(${area.angle})`);
        ellipse.setAttribute("rx", area.length);
        ellipse.setAttribute("ry", area.width);
        lengthHandle.setAttribute("cx", area.length);
        widthHandle.setAttribute("cy", area.width);
        rotationHandle.setAttribute("transform", `translate(${-area.length} 0) scale(${lengthHandle.r.baseVal.value})`);
        const radians = area.angle * Math.PI / 180;
        const cosine = Math.cos(radians);
        const sine = Math.sin(radians);
        for (const marker of overlay.parentElement.querySelectorAll("[data-world-x]")) {
            const x = Number(marker.dataset.worldX) - area.x;
            const z = Number(marker.dataset.worldZ) - area.z;
            const along = (x * cosine + z * sine) / area.length;
            const across = (z * cosine - x * sine) / area.width;
            marker.classList.toggle("abps-central-point", along * along + across * across <= 1);
        }
    }

    function position(event) {
        return new DOMPoint(event.clientX, event.clientY).matrixTransform(projection.getScreenCTM().inverse());
    }

    overlay.addEventListener("pointerdown", event => {
        const handle = event.target.dataset.handle;
        if (!handle || drag || event.button !== 0) {
            return;
        }
        const translation = shape.transform.baseVal.getItem(0).matrix;
        const area = {
            x: translation.e, z: translation.f, angle: shape.transform.baseVal.getItem(1).angle,
            length: ellipse.rx.baseVal.value, width: ellipse.ry.baseVal.value
        };
        drag = { handle, id: event.pointerId, start: position(event), original: area, area: { ...area } };
        overlay.setPointerCapture(event.pointerId);
        event.preventDefault();
    });

    overlay.addEventListener("pointermove", event => {
        if (!drag || drag.id !== event.pointerId) {
            return;
        }
        const point = position(event);
        const { original, area } = drag;
        const dx = point.x - original.x;
        const dz = point.y - original.z;
        const angle = original.angle * Math.PI / 180;
        switch (drag.handle) {
            case "center":
                area.x = Math.round(original.x + point.x - drag.start.x);
                area.z = Math.round(original.z + point.y - drag.start.y);
                break;
            case "length":
                area.length = Math.max(1, Math.round(dx * Math.cos(angle) + dz * Math.sin(angle)));
                break;
            case "width":
                area.width = Math.max(1, Math.round(dz * Math.cos(angle) - dx * Math.sin(angle)));
                break;
            case "rotation":
                area.angle = Math.round(Math.atan2(-dz, -dx) * 180 / Math.PI);
                break;
        }
        draw(area);
    });

    overlay.addEventListener("pointerup", event => {
        if (drag?.id === event.pointerId) {
            const area = drag.area;
            drag = null;
            editor.invokeMethodAsync("UpdateEllipse", area.x, area.z, area.length, area.width, area.angle);
        }
    });
    overlay.addEventListener("lostpointercapture", () => {
        if (drag) {
            draw(drag.original);
            drag = null;
        }
    });
}
