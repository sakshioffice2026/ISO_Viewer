
import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { FBXLoader } from 'three/addons/loaders/FBXLoader.js';
import { MeshoptDecoder } from 'three/addons/libs/meshopt_decoder.module.js';
import { initDrawingViewer, openDrawing, showDxfMessage } from './drawings-viewer.js';

const root = document.getElementById('viewerRoot');
const host = document.getElementById('viewer3d');
const loadingMsg = document.getElementById('loadingMsg');
const tooltip = document.getElementById('tooltip');
const statusMsg = document.getElementById('statusMsg');
const listWrap = document.getElementById('listWrap');
const modelName = document.getElementById('modelName');
const btnFitAll = document.getElementById('btnFitAll');
const btnZoomSel = document.getElementById('btnZoomSel');
const btnDim = document.getElementById('btnDim');
const btnUpAxis = document.getElementById('btnUpAxis');
const btnMoveModel = document.getElementById('btnMoveModel');
const tabs = document.querySelectorAll('.tab');

let modelUrls = [];
try {
    modelUrls = JSON.parse(root.dataset.modelUrls || '[]');
} catch {
    modelUrls = [];
}
const totalDrawings = root.dataset.totalDrawings;

const NO_SELECTION_MSG = 'Click a pipe in the 3D model, then choose a drawing from the list.';
const NOT_LINKED_MSG = 'Not linked: no drawing is linked to this line group.';

// ---------- three.js setup ----------
function canvasColor() {
    return getComputedStyle(document.documentElement).getPropertyValue('--canvas').trim() || '#2b3038';
}

const scene = new THREE.Scene();
scene.background = new THREE.Color(canvasColor());

const camera = new THREE.PerspectiveCamera(45, 1, 0.1, 100000);
camera.position.set(1, 1, 1);
scene.add(camera);

camera.add(new THREE.HemisphereLight(0xffffff, 0x555555, 1.6));
const headLight = new THREE.DirectionalLight(0xffffff, 1.8);
headLight.position.set(0.5, 1, 1);
camera.add(headLight);

const renderer = new THREE.WebGLRenderer({ antialias: true });
renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
host.appendChild(renderer.domElement);

const controls = new OrbitControls(camera, renderer.domElement);
controls.enableDamping = false;

const raycaster = new THREE.Raycaster();

const highlightMaterial = new THREE.MeshStandardMaterial({
    color: 0xff9800,
    emissive: 0x442200,
    side: THREE.DoubleSide
});
const dimMaterial = new THREE.MeshStandardMaterial({
    color: 0x9aa5b1,
    transparent: true,
    opacity: 0.15,
    depthWrite: false,
    side: THREE.DoubleSide
});

let modelRoot = null;
const meshes = [];
const groups = new Map();
let selectedName = null;
let dimOthers = false;
let upAxis = 'Y';

// ---------- model move mode ----------
let moveModelEnabled = false;
let modelDragging = false;
let dragPlane = new THREE.Plane();
let dragOffset = new THREE.Vector3();
const dragIntersection = new THREE.Vector3();
const dragPointer = new THREE.Vector2();
const dragRaycaster = new THREE.Raycaster();

function setMoveMode(enabled) {
    moveModelEnabled = enabled;

    if (btnMoveModel) {
        btnMoveModel.textContent = enabled ? 'Move model: On' : 'Move model: Off';
        btnMoveModel.classList.toggle('active', enabled);
        btnMoveModel.setAttribute('aria-pressed', String(enabled));
    }

    if (!enabled) {
        stopModelDrag();
    }

    renderer.domElement.style.cursor = enabled ? 'grab' : 'default';
    tooltip.hidden = true;
}

function getPointerRay(event) {
    const rect = renderer.domElement.getBoundingClientRect();

    dragPointer.set(
        ((event.clientX - rect.left) / rect.width) * 2 - 1,
        -((event.clientY - rect.top) / rect.height) * 2 + 1
    );

    dragRaycaster.setFromCamera(dragPointer, camera);
    return dragRaycaster;
}

function startModelDrag(event) {
    if (!moveModelEnabled || !modelRoot || event.button !== 0) return;

    event.preventDefault();
    event.stopPropagation();

    modelRoot.updateMatrixWorld(true);

    const box = new THREE.Box3().setFromObject(modelRoot);
    const center = box.isEmpty()
        ? modelRoot.getWorldPosition(new THREE.Vector3())
        : box.getCenter(new THREE.Vector3());

    const cameraDirection = new THREE.Vector3();
    camera.getWorldDirection(cameraDirection);

    // A camera-facing plane through the model center.
    dragPlane.setFromNormalAndCoplanarPoint(cameraDirection, center);

    const raycasterForPointer = getPointerRay(event);
    if (!raycasterForPointer.ray.intersectPlane(dragPlane, dragIntersection)) return;

    dragOffset.copy(modelRoot.position).sub(dragIntersection);

    modelDragging = true;
    controls.enabled = false;
    renderer.domElement.style.cursor = 'grabbing';
    tooltip.hidden = true;

    renderer.domElement.setPointerCapture(event.pointerId);
}

function moveModelDrag(event) {
    if (!moveModelEnabled || !modelDragging || !modelRoot) return;

    event.preventDefault();

    const raycasterForPointer = getPointerRay(event);
    if (!raycasterForPointer.ray.intersectPlane(dragPlane, dragIntersection)) return;

    modelRoot.position.copy(dragIntersection).add(dragOffset);
    modelRoot.updateMatrixWorld(true);
    requestRender();
}

function stopModelDrag(event) {
    if (!modelDragging) return;

    modelDragging = false;
    controls.enabled = true;

    if (event && renderer.domElement.hasPointerCapture(event.pointerId)) {
        renderer.domElement.releasePointerCapture(event.pointerId);
    }

    renderer.domElement.style.cursor = moveModelEnabled ? 'grab' : 'default';
    requestRender();
}

if (btnMoveModel) {
    btnMoveModel.addEventListener('click', () => {
        setMoveMode(!moveModelEnabled);
    });
}

// ---------- render on demand ----------
let renderPending = false;
function requestRender() {
    if (renderPending) return;
    renderPending = true;
    requestAnimationFrame(() => {
        renderPending = false;
        renderer.render(scene, camera);
    });
}

controls.addEventListener('change', requestRender);

document.addEventListener('themechange', () => {
    scene.background = new THREE.Color(canvasColor());
    requestRender();
});

function resize() {
    const width = host.clientWidth;
    const height = host.clientHeight;
    if (width === 0 || height === 0) return;
    renderer.setSize(width, height);
    camera.aspect = width / height;
    camera.updateProjectionMatrix();
    requestRender();
}

new ResizeObserver(resize).observe(host);
resize();

// ---------- model loading ----------
modelRoot = new THREE.Group();
scene.add(modelRoot);

function loadModel(url, index, total) {
    const isFbx = url.toLowerCase().split('?')[0].endsWith('.fbx');
    const loader = isFbx ? new FBXLoader() : new GLTFLoader().setMeshoptDecoder(MeshoptDecoder);

    return new Promise((resolve) => {
        loader.load(
            url,
            (loaded) => {
                const modelScene = isFbx ? loaded : loaded.scene;
                modelRoot.add(modelScene);

                modelScene.traverse((obj) => {
                    if (!obj.isMesh) return;
                    let top = obj;
                    while (top.parent && top.parent !== modelScene) top = top.parent;
                    obj.userData.baseMaterial = obj.material;
                    obj.userData.groupName = top.userData.name || top.userData.originalName || top.name || null;
                    meshes.push(obj);
                });

                modelScene.children.forEach((obj) => {
                    const name = obj.userData.name || obj.userData.originalName || obj.name;
                    if (!name) return;
                    if (!groups.has(name)) groups.set(name, []);
                    groups.get(name).push(obj);
                });

                resolve(true);
            },
            (progress) => {
                if (progress.total > 0) {
                    loadingMsg.textContent = 'Loading model ' + (index + 1) + ' of ' + total + '... ' +
                        Math.round((progress.loaded / progress.total) * 100) + '%';
                }
            },
            (error) => {
                console.error('Model load failed:', url, error);
                resolve(false);
            }
        );
    });
}

(async () => {
    if (modelUrls.length === 0) {
        loadingMsg.textContent = 'No 3D model uploaded yet.';
        return;
    }

    let loadedCount = 0;
    for (let i = 0; i < modelUrls.length; i++) {
        loadingMsg.textContent = 'Loading model ' + (i + 1) + ' of ' + modelUrls.length + '...';
        if (await loadModel(modelUrls[i], i, modelUrls.length)) loadedCount++;
    }

    if (loadedCount === 0) {
        loadingMsg.textContent = 'Could not load the 3D model.';
        return;
    }

    applyUpAxis();
    fitAll();
    loadingMsg.hidden = true;

    if (modelName) {
        const label = loadedCount === 1
            ? decodeURIComponent(modelUrls[0].split('/').pop())
            : loadedCount + ' models';
        modelName.textContent = label + ' \u00b7 ' + groups.size + ' line groups \u00b7 ' + totalDrawings + ' drawings';
    }
    if (activeTab === 'groups') renderList();
})();

// ---------- camera helpers ----------
function fitToBox(box) {
    if (box.isEmpty()) return;

    const size = box.getSize(new THREE.Vector3());
    const center = box.getCenter(new THREE.Vector3());
    const maxDim = Math.max(size.x, size.y, size.z) || 1;
    const fov = (camera.fov * Math.PI) / 180;
    const distance = (maxDim / (2 * Math.tan(fov / 2))) * 1.4;

    const direction = camera.position.clone().sub(controls.target);
    if (direction.lengthSq() === 0) direction.set(1, 1, 1);
    direction.normalize();

    camera.position.copy(center).addScaledVector(direction, distance);
    camera.near = Math.max(maxDim / 1000, 0.01);
    camera.far = maxDim * 100 + distance;
    camera.updateProjectionMatrix();

    controls.target.copy(center);
    controls.update();
    requestRender();
}

function fitAll() {
    if (!modelRoot) return;
    modelRoot.updateMatrixWorld(true);
    fitToBox(new THREE.Box3().setFromObject(modelRoot));
}

function zoomToSelection() {
    if (!modelRoot || !selectedName || !groups.has(selectedName)) return;
    modelRoot.updateMatrixWorld(true);
    const box = new THREE.Box3();
    groups.get(selectedName).forEach((obj) => box.expandByObject(obj));
    fitToBox(box);
}

function applyUpAxis() {
    btnUpAxis.textContent = 'Up axis: ' + upAxis;
    if (!modelRoot) return;
    modelRoot.rotation.x = upAxis === 'Z' ? -Math.PI / 2 : 0;
    modelRoot.updateMatrixWorld(true);
}

// ---------- highlight / dim ----------
function applyStyles() {
    meshes.forEach((mesh) => {
        if (selectedName && mesh.userData.groupName === selectedName) {
            mesh.material = highlightMaterial;
        } else if (selectedName && dimOthers) {
            mesh.material = dimMaterial;
        } else {
            mesh.material = mesh.userData.baseMaterial;
        }
    });
    requestRender();
}

// ---------- picking ----------
function pickMesh(clientX, clientY) {
    const rect = renderer.domElement.getBoundingClientRect();
    const pointer = new THREE.Vector2(
        ((clientX - rect.left) / rect.width) * 2 - 1,
        -((clientY - rect.top) / rect.height) * 2 + 1
    );
    raycaster.setFromCamera(pointer, camera);
    const hits = raycaster.intersectObjects(meshes, false);
    return hits.length > 0 ? hits[0].object : null;
}

let hoverEvent = null;
let hoverScheduled = false;

renderer.domElement.addEventListener('pointermove', (e) => {
    if (moveModelEnabled) {
        if (modelDragging) {
            moveModelDrag(e);
        } else {
            renderer.domElement.style.cursor = 'grab';
        }
        tooltip.hidden = true;
        return;
    }

    if (e.buttons !== 0) {
        tooltip.hidden = true;
        return;
    }

    hoverEvent = e;
    if (hoverScheduled) return;
    hoverScheduled = true;
    requestAnimationFrame(() => {
        hoverScheduled = false;
        updateHover(hoverEvent);
    });
});

renderer.domElement.addEventListener('pointerleave', () => {
    if (!modelDragging) tooltip.hidden = true;
});

function updateHover(e) {
    const mesh = pickMesh(e.clientX, e.clientY);
    const name = mesh ? mesh.userData.groupName : null;

    if (!name) {
        tooltip.hidden = true;
        renderer.domElement.style.cursor = 'default';
        return;
    }

    const rect = host.getBoundingClientRect();
    tooltip.textContent = name;
    tooltip.style.left = (e.clientX - rect.left + 12) + 'px';
    tooltip.style.top = (e.clientY - rect.top + 12) + 'px';
    tooltip.hidden = false;
    renderer.domElement.style.cursor = 'pointer';
}

let downPoint = null;

renderer.domElement.addEventListener('pointerdown', (e) => {
    if (moveModelEnabled) {
        startModelDrag(e);
        return;
    }

    downPoint = { x: e.clientX, y: e.clientY };
});

renderer.domElement.addEventListener('pointerup', (e) => {
    if (moveModelEnabled) {
        stopModelDrag(e);
        return;
    }

    if (!downPoint || e.button !== 0) return;
    const moved = Math.hypot(e.clientX - downPoint.x, e.clientY - downPoint.y);
    downPoint = null;
    if (moved > 5) return;

    const mesh = pickMesh(e.clientX, e.clientY);
    const name = mesh ? mesh.userData.groupName : null;

    if (name) {
        selectGroup(name, false);
    } else {
        clearSelection();
    }
});

renderer.domElement.addEventListener('pointercancel', (e) => {
    stopModelDrag(e);
});

renderer.domElement.addEventListener('lostpointercapture', () => {
    if (modelDragging) {
        modelDragging = false;
        controls.enabled = true;
        renderer.domElement.style.cursor = moveModelEnabled ? 'grab' : 'default';
    }
});

// ---------- right pane state ----------
let activeTab = 'sel';
let currentGroup = null;
let currentDwg = null;
let allDrawings = null;
let allDrawingsLoading = false;
let groupFilter = '';
const groupCounts = new Map();
let lookupToken = 0;

function setStatus(text) {
    statusMsg.textContent = text;
}

function esc(value) {
    return String(value ?? '').replace(/[&<>\"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '\"': '&quot;' })[c]);
}

// ---------- right pane rendering ----------
function drawingMeta(d) {
    const parts = [];
    if (d.media) parts.push('Media: ' + d.media);
    if (d.unit || d.flange) parts.push('Unit ' + (d.unit || '?') + ' / flange ' + (d.flange || '?'));
    if (d.endLine) parts.push('to ' + (d.endFlange ? d.endFlange + ' ' : '') + d.endLine);
    if (d.nd) parts.push('ND ' + d.nd);
    return parts.join('  \u00b7  ');
}

function drawingRow(d) {
    const meta = drawingMeta(d);
    return '<div class="row' + (d.dwgNumber === currentDwg ? ' on' : '') + '" data-dwg="' + esc(d.dwgNumber) + '">' +
        '<div class="t">' + esc(d.title || d.dwgNumber) + '</div>' +
        '<span class="badge ' + (d.hasDxf ? 'ok' : 'no') + '">' + (d.hasDxf ? 'DXF' : 'no DXF') + '</span>' +
        '<div class="m">' + esc(d.dwgNumber) + (meta ? '  \u00b7  ' + esc(meta) : '') + '</div>' +
        '</div>';
}

function renderList() {
    tabs.forEach((t) => t.classList.toggle('on', t.dataset.tab === activeTab));

    if (activeTab === 'sel') renderSelected();
    else if (activeTab === 'groups') renderGroups();
    else renderAllDrawings();
}

function renderSelected() {
    if (!selectedName) {
        listWrap.innerHTML = '<div class="empty">No pipe selected yet. Click a pipe in the 3D view.</div>';
        return;
    }

    let body;
    if (!currentGroup) {
        body = '<div class="empty">Loading drawings...</div>';
    } else if (currentGroup.drawings.length === 0) {
        body = '<div class="empty">No isometric drawing is linked to this line group.<br>Add one under Admin &gt; Overrides.</div>';
    } else {
        body = currentGroup.drawings.map(drawingRow).join('');
    }

    listWrap.innerHTML =
        '<div class="sel"><div class="k">Line group</div><div class="v">' + esc(selectedName) + '</div></div>' + body;
}

function renderGroups() {
    listWrap.innerHTML =
        '<div class="search"><input type="text" id="groupSearch" placeholder="Search line groups..." value="' + esc(groupFilter) + '"></div>' +
        '<div id="groupList"></div>';

    document.getElementById('groupSearch').addEventListener('input', (e) => {
        groupFilter = e.target.value;
        fillGroupList();
    });
    fillGroupList();
}

function fillGroupList() {
    const filter = groupFilter.toLowerCase();
    const names = [...groups.keys()]
        .sort((a, b) => a.localeCompare(b, undefined, { numeric: true }))
        .filter((n) => n.toLowerCase().includes(filter));

    document.getElementById('groupList').innerHTML = names.length
        ? names.map((n) => {
            const count = groupCounts.get(n) || 0;
            return '<div class="row' + (n === selectedName ? ' on' : '') + '" data-group="' + esc(n) + '">' +
                '<div class="t">' + esc(n) + '</div>' +
                '<span class="badge ' + (count ? 'ok' : 'no') + '">' + count + ' drawing' + (count === 1 ? '' : 's') + '</span>' +
                '</div>';
        }).join('')
        : '<div class="empty">Nothing found.</div>';
}

function renderAllDrawings() {
    if (allDrawings === null) {
        listWrap.innerHTML = '<div class="empty">Loading drawings...</div>';
        loadAllDrawings();
        return;
    }

    listWrap.innerHTML = allDrawings.length
        ? allDrawings.map(drawingRow).join('')
        : '<div class="empty">No drawings found. Upload DXF files under Admin.</div>';
}

// ---------- data loading ----------
async function loadGroupCounts() {
    try {
        const response = await fetch('/api/lookup/groups');
        if (response.ok) {
            (await response.json()).forEach((g) => groupCounts.set(g.groupName, g.drawingCount));
        }
    } catch { /* counts stay empty */ }

    if (activeTab === 'groups') renderList();
}

async function loadAllDrawings() {
    if (allDrawingsLoading) return;
    allDrawingsLoading = true;

    try {
        const response = await fetch('/api/lookup/drawings');
        allDrawings = response.ok ? await response.json() : [];
    } catch {
        allDrawings = [];
    }

    allDrawingsLoading = false;
    if (activeTab === 'all') renderList();
}

// ---------- selection and lookup ----------
function selectGroup(name, zoom) {
    selectedName = name;
    activeTab = 'sel';
    currentGroup = null;
    currentDwg = null;

    applyStyles();
    setStatus('Selected: ' + name);
    renderList();
    if (zoom) zoomToSelection();
    loadGroup(name);
}

function clearSelection() {
    if (!selectedName) return;
    selectedName = null;
    currentGroup = null;
    currentDwg = null;
    lookupToken++;

    applyStyles();
    setStatus('Click a pipe');
    showDxfMessage(NO_SELECTION_MSG);
    if (activeTab !== 'groups') renderList();
}

async function loadGroup(name) {
    const token = ++lookupToken;
    showDxfMessage('Loading drawings...');

    try {
        const response = await fetch('/api/lookup/group?name=' + encodeURIComponent(name));
        if (token !== lookupToken) return;

        if (response.status === 404) {
            currentGroup = { drawings: [] };
        } else if (response.ok) {
            currentGroup = await response.json();
            if (token !== lookupToken) return;
            currentGroup.drawings = currentGroup.drawings || [];
        } else {
            throw new Error('Lookup failed');
        }

        const count = currentGroup.drawings.length;
        setStatus('Selected: ' + name + ' \u2013 ' + count + ' drawing' + (count === 1 ? '' : 's'));
        if (activeTab === 'sel') renderList();
        showDrawings(currentGroup);
    } catch {
        if (token === lookupToken) {
            showDxfMessage('Could not load drawings for this line group.');
        }
    }
}

function showDrawings(group) {
    const drawings = group.drawings;

    if (drawings.length === 0) {
        showDxfMessage(NOT_LINKED_MSG);
    } else if (drawings.length === 1) {
        openOrExplain(drawings[0]);
    } else {
        showDxfMessage('Several drawings belong to this line group. Choose one from the list.');
    }
}

function openOrExplain(drawing) {
    currentDwg = drawing.dwgNumber;
    if (activeTab !== 'groups') renderList();

    if (drawing.hasDxf) {
        openDrawing(drawing);
    } else {
        showDxfMessage('Drawing ' + drawing.dwgNumber + ' is linked, but its DXF file has not been uploaded yet.');
    }
}

// ---------- list and tab events ----------
listWrap.addEventListener('click', (e) => {
    const groupRow = e.target.closest('[data-group]');
    if (groupRow) {
        selectGroup(groupRow.dataset.group, true);
        return;
    }

    const dwgRow = e.target.closest('[data-dwg]');
    if (!dwgRow) return;

    const source = activeTab === 'all' ? (allDrawings || []) : (currentGroup ? currentGroup.drawings : []);
    const drawing = source.find((d) => d.dwgNumber === dwgRow.dataset.dwg);
    if (drawing) openOrExplain(drawing);
});

tabs.forEach((tab) => {
    tab.addEventListener('click', () => {
        activeTab = tab.dataset.tab;
        renderList();
    });
});

// ---------- toolbar ----------
btnFitAll.addEventListener('click', fitAll);
btnZoomSel.addEventListener('click', zoomToSelection);

btnDim.addEventListener('click', () => {
    dimOthers = !dimOthers;
    btnDim.classList.toggle('active', dimOthers);
    applyStyles();
});

btnUpAxis.addEventListener('click', () => {
    upAxis = upAxis === 'Y' ? 'Z' : 'Y';
    applyUpAxis();
    fitAll();
});

// ---------- start ----------
initDrawingViewer();
renderList();
loadGroupCounts();
