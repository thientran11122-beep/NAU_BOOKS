(() => {
    if (window.location.pathname !== "/") return;

    const popup = document.querySelector("[data-event-popup]");
    const backdrop = popup?.querySelector("[data-popup-backdrop]");
    const dialog = popup?.querySelector(".event-popup__dialog");
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
    const sessionKey = "nau-event-popup-confetti";

    if (!popup || !backdrop || !dialog || reducedMotion.matches) return;

    try {
        if (window.sessionStorage.getItem(sessionKey) === "fired") return;
    } catch (error) {
        console.warn("Event confetti session storage is unavailable.", error);
    }

    let hasRun = false;
    let animationFrame = 0;
    let canvas = null;
    let observer = null;

    const cleanup = () => {
        if (animationFrame) {
            window.cancelAnimationFrame(animationFrame);
            animationFrame = 0;
        }

        canvas?.remove();
        canvas = null;
        observer?.disconnect();
    };

    const fire = () => {
        if (hasRun ||
            popup.hidden ||
            !popup.classList.contains("event-popup--visible") ||
            reducedMotion.matches) {
            return;
        }

        hasRun = true;
        observer?.disconnect();
        try {
            window.sessionStorage.setItem(sessionKey, "fired");
        } catch (error) {
            console.warn("Could not save event confetti state.", error);
        }

        canvas = document.createElement("canvas");
        canvas.className = "event-popup__confetti";
        canvas.setAttribute("aria-hidden", "true");
        backdrop.appendChild(canvas);

        const context = canvas.getContext("2d");
        if (!context) {
            cleanup();
            return;
        }

        const colors = ["#d62839", "#f7c843", "#1976bd", "#ffffff", "#35a66b"];
        const particles = [];
        const pixelRatio = Math.min(window.devicePixelRatio || 1, 2);
        const width = window.innerWidth;
        const height = window.innerHeight;
        const startedAt = performance.now();
        const duration = 2600;

        canvas.width = Math.round(width * pixelRatio);
        canvas.height = Math.round(height * pixelRatio);
        context.setTransform(pixelRatio, 0, 0, pixelRatio, 0, 0);

        const burst = (x, y, count, direction, spread, minSpeed, maxSpeed) => {
            for (let index = 0; index < count; index++) {
                const angle = direction + (Math.random() - 0.5) * spread;
                const speed = minSpeed + Math.random() * (maxSpeed - minSpeed);
                particles.push({
                    x,
                    y,
                    velocityX: Math.cos(angle) * speed,
                    velocityY: Math.sin(angle) * speed - 1.5,
                    gravity: 0.08 + Math.random() * 0.1,
                    rotation: Math.random() * Math.PI,
                    rotationSpeed: (Math.random() - 0.5) * 0.28,
                    width: 3 + Math.random() * 5,
                    height: 6 + Math.random() * 8,
                    color: colors[Math.floor(Math.random() * colors.length)],
                    life: 1700 + Math.random() * 800
                });
            }
        };

        const bounds = dialog.getBoundingClientRect();
        burst(8, height * 0.52, 48, -0.15, 1.15, 4, 9);
        burst(width - 8, height * 0.52, 48, Math.PI + 0.15, 1.15, 4, 9);
        burst(Math.max(4, bounds.left - 5), bounds.top + bounds.height * 0.3,
            12, Math.PI, 1.1, 2.5, 6);
        burst(Math.min(width - 4, bounds.right + 5), bounds.top + bounds.height * 0.7,
            12, 0, 1.1, 2.5, 6);
        burst(bounds.left + bounds.width * 0.25, Math.max(4, bounds.top - 5),
            10, -Math.PI / 2, 1.2, 2.5, 6);
        burst(bounds.left + bounds.width * 0.75, Math.min(height - 4, bounds.bottom + 5),
            10, Math.PI / 2, 1.2, 2.5, 6);

        const animate = now => {
            if (!canvas || popup.hidden) {
                cleanup();
                return;
            }

            const elapsed = now - startedAt;
            context.clearRect(0, 0, width, height);

            for (const particle of particles) {
                const fade = Math.max(0, 1 - elapsed / particle.life);
                particle.velocityY += particle.gravity;
                particle.x += particle.velocityX;
                particle.y += particle.velocityY;
                particle.rotation += particle.rotationSpeed;

                context.save();
                context.globalAlpha = fade;
                context.fillStyle = particle.color;
                context.translate(particle.x, particle.y);
                context.rotate(particle.rotation);
                context.scale(1, 0.55 + Math.abs(Math.sin(elapsed / 90)) * 0.45);
                context.fillRect(
                    -particle.width / 2,
                    -particle.height / 2,
                    particle.width,
                    particle.height);
                context.restore();
            }

            if (elapsed < duration) {
                animationFrame = window.requestAnimationFrame(animate);
            } else {
                cleanup();
            }
        };

        animationFrame = window.requestAnimationFrame(animate);
    };

    observer = new MutationObserver(fire);
    observer.observe(popup, {
        attributes: true,
        attributeFilter: ["class", "hidden"]
    });
    fire();
})();
