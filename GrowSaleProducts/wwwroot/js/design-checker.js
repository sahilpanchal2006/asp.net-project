// The upload page. Everything here is a convenience: the server repeats every check.
(() => {
    const form = document.querySelector('#checker-form');
    if (!form) return;

    const maxBytes = Number(form.dataset.maxMb) * 1024 * 1024;
    const allowed = { jpg: 'JPG', jpeg: 'JPEG', png: 'PNG', webp: 'WEBP', pdf: 'PDF' };
    const input = document.querySelector('#designFile');
    const zone = document.querySelector('#drop-zone');
    const errorBox = document.querySelector('#file-error');
    const preview = document.querySelector('#file-preview');
    const media = document.querySelector('#preview-media');
    let objectUrl = null;

    const showError = message => {
        errorBox.textContent = message;
        errorBox.classList.toggle('d-none', !message);
    };

    const setFact = (id, value) => { document.querySelector(id).textContent = value; };

    const describeSize = bytes => bytes >= 1024 * 1024 ? `${(bytes / 1024 / 1024).toFixed(2)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;

    const showFile = file => {
        showError('');
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        media.replaceChildren();
        preview.classList.add('d-none');
        if (!file) return;

        const extension = file.name.split('.').pop().toLowerCase();
        if (!allowed[extension]) {
            showError('Please choose a JPG, JPEG, PNG, WEBP or PDF file.');
            input.value = '';
            return;
        }
        if (file.size > maxBytes) {
            showError(`This file is ${describeSize(file.size)}. Files must be ${form.dataset.maxMb} MB or smaller.`);
            input.value = '';
            return;
        }

        setFact('#fact-name', file.name);
        setFact('#fact-size', describeSize(file.size));
        setFact('#fact-format', allowed[extension]);
        objectUrl = URL.createObjectURL(file);

        if (extension === 'pdf') {
            setFact('#fact-dimensions', 'Measured when you check it');
            const frame = document.createElement('iframe');
            frame.src = objectUrl;
            frame.title = 'PDF preview';
            media.append(frame);
        } else {
            setFact('#fact-dimensions', 'Reading…');
            const image = new Image();
            image.alt = 'Preview of your design';
            image.onload = () => setFact('#fact-dimensions', `${image.naturalWidth} × ${image.naturalHeight} px`);
            image.onerror = () => {
                setFact('#fact-dimensions', 'Could not be read');
                showError('This image could not be read. It may be damaged, so please save it again.');
            };
            image.src = objectUrl;
            media.append(image);
        }
        preview.classList.remove('d-none');
    };

    input.addEventListener('change', () => showFile(input.files[0]));

    ['dragenter', 'dragover'].forEach(name => zone.addEventListener(name, event => {
        event.preventDefault();
        zone.classList.add('is-dragging');
    }));
    ['dragleave', 'drop'].forEach(name => zone.addEventListener(name, event => {
        event.preventDefault();
        zone.classList.remove('is-dragging');
    }));
    zone.addEventListener('drop', event => {
        if (!event.dataTransfer.files.length) return;
        input.files = event.dataTransfer.files;
        showFile(input.files[0]);
    });

    // Choosing a category narrows the services and suggests the usual printing type.
    const categorySelect = document.querySelector('#category-select');
    const serviceSelect = document.querySelector('#service-select');
    const profileSelect = document.querySelector('#profile-select');
    const widthInput = document.querySelector('#print-width');
    const heightInput = document.querySelector('#print-height');
    const unitSelect = document.querySelector('#print-unit');
    const materialSelect = document.querySelector('#material-select');
    const presetButtons = document.querySelectorAll('.checker-preset-btn');

    const filterServices = () => {
        const category = categorySelect.value;
        serviceSelect.querySelectorAll('option[data-category]').forEach(option => {
            const hidden = Boolean(category) && option.dataset.category !== category;
            option.hidden = hidden;
            option.disabled = hidden;
            if (hidden && option.selected) serviceSelect.value = '';
        });
    };

    // Unit conversion
    let currentUnit = unitSelect?.value || 'mm';
    const toMm = (val, unit) => {
        if (unit === 'cm') return val * 10;
        if (unit === 'in') return val * 25.4;
        return val;
    };
    const fromMm = (mmVal, targetUnit) => {
        if (targetUnit === 'cm') return parseFloat((mmVal / 10).toFixed(2));
        if (targetUnit === 'in') return parseFloat((mmVal / 25.4).toFixed(2));
        return parseFloat(mmVal.toFixed(2));
    };

    unitSelect?.addEventListener('change', (e) => {
        const newUnit = e.target.value;
        if (currentUnit !== newUnit && widthInput && heightInput) {
            const w = parseFloat(widthInput.value);
            const h = parseFloat(heightInput.value);
            if (!isNaN(w) && w > 0) widthInput.value = fromMm(toMm(w, currentUnit), newUnit);
            if (!isNaN(h) && h > 0) heightInput.value = fromMm(toMm(h, currentUnit), newUnit);
            currentUnit = newUnit;
        }
    });

    // Preset button handlers
    presetButtons.forEach(btn => {
        btn.addEventListener('click', () => {
            presetButtons.forEach(b => b.classList.remove('btn-brand', 'text-white'));
            btn.classList.add('btn-brand', 'text-white');

            if (widthInput) widthInput.value = btn.dataset.w;
            if (heightInput) heightInput.value = btn.dataset.h;
            if (unitSelect) {
                unitSelect.value = btn.dataset.u;
                currentUnit = btn.dataset.u;
            }
            if (profileSelect && btn.dataset.profile) {
                profileSelect.value = btn.dataset.profile;
            }
            if (materialSelect && btn.dataset.material) {
                // Select matching option
                const opt = [...materialSelect.options].find(o => o.value === btn.dataset.material);
                if (opt) materialSelect.value = opt.value;
            }
        });
    });

    categorySelect.addEventListener('change', () => {
        filterServices();
        const suggested = categorySelect.selectedOptions[0]?.dataset.profile;
        if (suggested) profileSelect.value = suggested;

        // Suggest predefined dimension based on category if empty
        const catText = categorySelect.selectedOptions[0]?.text || '';
        if (catText.includes('Large Format') || catText.includes('Signage')) {
            const bannerPreset = document.querySelector('.checker-preset-btn[data-profile="largeformat"]');
            if (bannerPreset && (!widthInput.value || widthInput.value === '0')) bannerPreset.click();
        } else if (catText.includes('Screen Printing')) {
            const tshirtPreset = document.querySelector('.checker-preset-btn[data-profile="screen"]');
            if (tshirtPreset && (!widthInput.value || widthInput.value === '0')) tshirtPreset.click();
        } else if (catText.includes('Digital Printing')) {
            const cardPreset = document.querySelector('.checker-preset-btn[data-profile="digital"]');
            if (cardPreset && (!widthInput.value || widthInput.value === '0')) cardPreset.click();
        }
    });
    filterServices();

    form.addEventListener('submit', () => {
        if (!form.checkValidity()) return;
        const button = document.querySelector('#analyze-button');
        button.disabled = true;
        button.querySelector('.spinner-border').classList.remove('d-none');
        button.querySelector('[data-label]').textContent = 'Checking your design…';
    });
})();
