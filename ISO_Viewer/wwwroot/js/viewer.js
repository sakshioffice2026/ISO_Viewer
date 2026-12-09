import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { initDrawingViewer, openDrawing, showDxfMessage } from './drawing-viewer.js';

const root = document.getElementById('viewerRoot');
const host = document.getElementById('viewer3d');
const loadingMsg = document.getElementById('loadingMsg');
const tooltip = document.getElementById('tooltip');
const selectedLabel = document.getElementById('selectedGroup');
const drawingList = document.getElementById('drawingList');
const btnFitAll = document.getElementById('btnFitAll');
const btnZoomSel = document.getElementById('btnZoomSel');
const btnDim = document.getElementById('btnDim');
const selUpAxis = document.getElementById('selUpAxis');

const modelUrl = root.dataset.modelUrl;

// ---------- three.js setup ----------
const scene = new THREE.Scene();
scene.background = new THREE.Color(0xdfe5ec);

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
const groups = new Map(); // group name -> top-level objects
let selectedName = null;
let dimOthers = false;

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
new GLTFLoader().load(
    modelUrl,
    (gltf) => {
        modelRoot = gltf.scene;
        scene.add(modelRoot);

        modelRoot.traverse((obj) => {
            if (!obj.isMesh) return;
            let top = obj;
            while (top.parent && top.parent !== modelRoot) top = top.parent;
            obj.userData.baseMaterial = obj.material;
            obj.userData.groupName = top.userData.name || top.name || null;
            meshes.push(obj);
        });

        modelRoot.children.forEach((obj) => {
            const name = obj.userData.name || obj.name;
            if (!name) return;
            if (!groups.has(name)) groups.set(name, []);
            groups.get(name).push(obj);
        });

        applyUpAxis();
        fitAll();
        loadingMsg.hidden = true;
    },
    (progress) => {
        if (progress.total > 0) {
            loadingMsg.textContent = 'Loading model... ' + Math.round((progress.loaded / progress.total) * 100) + '%';
        }
    },
    () => {
        loadingMsg.textContent = 'Could not load the 3D model.';
    }
);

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
    if (!modelRoot) return;
    modelRoot.rotation.x = selUpAxis.value === 'Z' ? -Math.PI / 2 : 0;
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
    tooltip.hidden = true;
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
    downPoint = { x: e.clientX, y: e.clientY };
});

renderer.domElement.addEventListener('pointerup', (e) => {
    if (!downPoint || e.button !== 0) return;
    const moved = Math.hypot(e.clientX - downPoint.x, e.clientY - downPoint.y);
    downPoint = null;
    if (moved > 5) return;

    const mesh = pickMesh(e.clientX, e.clientY);
    const name = mesh ? mesh.userData.groupName : null;

    if (name) {
        selectGroup(name);
    } else {
        clearSelection();
    }
});

// ---------- selection and lookup ----------
let lookupToken = 0;

function selectGroup(name) {
    if (name === selectedName) return;
    selectedName = name;
    selectedLabel.textContent = name;
    applyStyles();
    loadGroup(name);
}

function clearSelection() {
    if (!selectedName) return;
    selectedName = null;
    lookupToken++;
    selectedLabel.textContent = 'No pipe selected';
    drawingList.hidden = true;
    drawingList.innerHTML = '';
    showDxfMessage('Click a pipe in the 3D model.');
    applyStyles();
}

async function loadGroup(name) {
    const token = ++lookupToken;
    drawingList.hidden = true;
    drawingList.innerHTML = '';
    showDxfMessage('Loading drawings...');

    try {
        const response = await fetch('/api/lookup/group?name=' + encodeURIComponent(name));
        if (token !== lookupToken) return;

        if (response.status === 404) {
            showDxfMessage('Not linked: no drawing is linked to this line group.');
            return;
        }
        if (!response.ok) throw new Error('Lookup failed');

        const group = await response.json();
        if (token !== lookupToken) return;
        showDrawings(group);
    } catch {
        if (token === lookupToken) {
            showDxfMessage('Could not load drawings for this line group.');
        }
    }
}

function showDrawings(group) {
    const drawings = group.drawings || [];

    if (drawings.length === 0) {
        showDxfMessage('Not linked: no drawing is linked to this line group.');
        return;
    }

    if (drawings.length === 1) {
        openOrExplain(drawings[0]);
        return;
    }

    renderDrawingList(drawings);
    showDxfMessage('Select a drawing from the list.');
}

function openOrExplain(drawing) {
    if (drawing.hasDxf) {
        openDrawing(drawing);
    } else {
        showDxfMessage('Drawing ' + drawing.dwgNumber + ' is linked, but its DXF file has not been uploaded yet.');
    }
}

function renderDrawingList(drawings) {
    drawingList.innerHTML = '';

    drawings.forEach((drawing) => {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'drawing-item' + (drawing.hasDxf ? '' : ' no-dxf');
        button.textContent = drawing.dwgNumber + (drawing.title ? ' - ' + drawing.title : '');
        if (!drawing.hasDxf) button.title = 'DXF not uploaded';

        button.addEventListener('click', () => {
            drawingList.querySelectorAll('.drawing-item').forEach((b) => b.classList.remove('active'));
            button.classList.add('active');
            openOrExplain(drawing);
        });

        drawingList.appendChild(button);
    });

    drawingList.hidden = false;
}

// ---------- toolbar ----------
btnFitAll.addEventListener('click', fitAll);
btnZoomSel.addEventListener('click', zoomToSelection);

btnDim.addEventListener('click', () => {
    dimOthers = !dimOthers;
    btnDim.classList.toggle('active', dimOthers);
    applyStyles();
});

selUpAxis.addEventListener('change', () => {
    applyUpAxis();
    fitAll();
});

initDrawingViewer();