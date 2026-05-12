#if STEAM_SERVICES || UNITY_SERVICES
using UnityEditor;
using UnityEngine;

namespace Ignitives.MultiplayerEngine.Editor
{
    [CustomEditor(typeof(WeaponManager))]
    public class WeaponManagerEditor : UnityEditor.Editor
    {
        // Editor state
        private static bool isEditMode = false;
        private static bool isAimMode = true;
        private static HandleTarget selectedHandle = HandleTarget.None;
        private static HandleMode handleMode = HandleMode.Move;

        // Panel dragging
        private static Vector2 panelPosition = new Vector2(-1, -1);
        private static bool isDraggingPanel = false;
        private static Vector2 dragOffset;

        // Cached transforms for reset
        private static Vector3[] originalPositions = new Vector3[5];
        private static Quaternion[] originalRotations = new Quaternion[5];
        private static bool hasCachedOriginals = false;

        // GUI settings
        private const float PANEL_WIDTH = 240f;
        private const float PANEL_HEIGHT = 520f;
        private const float HEADER_HEIGHT = 32f;

        // Colors
        private static readonly Color PANEL_BG = new Color(0.12f, 0.12f, 0.14f, 0.98f);
        private static readonly Color HEADER_BG = new Color(0.15f, 0.32f, 0.52f, 1f);
        private static readonly Color SECTION_BG = new Color(0.16f, 0.16f, 0.19f, 1f);
        private static readonly Color BORDER_COLOR = new Color(0.22f, 0.42f, 0.65f, 1f);
        private static readonly Color BUTTON_BG = new Color(0.18f, 0.18f, 0.21f, 1f);
        private static readonly Color BUTTON_HOVER = new Color(0.24f, 0.24f, 0.28f, 1f);
        private static readonly Color ACCENT_BLUE = new Color(0.3f, 0.6f, 0.95f, 1f);
        private static readonly Color ACCENT_GREEN = new Color(0.3f, 0.8f, 0.5f, 1f);
        private static readonly Color ACCENT_RED = new Color(0.9f, 0.35f, 0.35f, 1f);
        private static readonly Color TEXT_BRIGHT = new Color(0.95f, 0.95f, 0.97f, 1f);
        private static readonly Color TEXT_DIM = new Color(0.5f, 0.52f, 0.58f, 1f);

        // Handle colors
        private static readonly Color WEAPON_COLOR = new Color(0.35f, 0.7f, 1f, 1f);
        private static readonly Color RIGHT_HAND_COLOR = new Color(0.4f, 0.92f, 0.5f, 1f);
        private static readonly Color LEFT_HAND_COLOR = new Color(1f, 0.82f, 0.3f, 1f);
        private static readonly Color HINT_COLOR = new Color(1f, 0.55f, 0.3f, 1f);

        private enum HandleTarget { None, Weapon, RightHand, LeftHand, RightElbow, LeftElbow }
        private enum HandleMode { Move, Rotate }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var wm = (WeaponManager)target;

            SerializedProperty prop = serializedObject.GetIterator();
            bool enterChildren = true;
            while (prop.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (prop.name == "weaponIk")
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.PropertyField(prop, true);
                    GUI.enabled = wm.shooterWeapon != null && wm.weaponIk != null;
                    GUI.backgroundColor = isEditMode ? ACCENT_GREEN : ACCENT_BLUE;
                    if (GUILayout.Button(isEditMode ? "✓ Editing" : "Edit IK", GUILayout.Width(80), GUILayout.Height(20)))
                    {
                        isEditMode = !isEditMode;
                        if (isEditMode)
                        {
                            panelPosition = new Vector2(-1, -1);
                            // Set editor mode ON so we can manually adjust transforms
                            SetEditorMode(wm, true);
                            SetAimMode(wm, isAimMode);
                            CacheOriginalTransforms(wm.shooterWeapon);
                            SceneView.RepaintAll();
                        }
                        else
                        {
                            SetEditorMode(wm, false);
                            SetAimModeRaw(wm, false); // Reset aim on close
                            selectedHandle = HandleTarget.None;
                            hasCachedOriginals = false;
                        }
                    }
                    GUI.backgroundColor = Color.white;
                    GUI.enabled = true;
                    EditorGUILayout.EndHorizontal();
                }
                else
                {
                    EditorGUILayout.PropertyField(prop, true);
                }
            }
            serializedObject.ApplyModifiedProperties();
        }

        private void OnSceneGUI()
        {
            if (!isEditMode) return;
            var wm = (WeaponManager)target;
            if (wm.shooterWeapon == null) return;

            Handles.BeginGUI();
            DrawPanel(wm);
            Handles.EndGUI();

            DrawGizmos(wm.shooterWeapon);
            DrawActiveHandle(wm.shooterWeapon);
        }

        private void DrawPanel(WeaponManager wm)
        {
            var sv = SceneView.currentDrawingSceneView;
            if (sv == null) return;

            float sw = sv.position.width, sh = sv.position.height;
            if (panelPosition.x < 0) panelPosition = new Vector2(sw - PANEL_WIDTH - 20, sh - PANEL_HEIGHT - 50);
            panelPosition.x = Mathf.Clamp(panelPosition.x, 0, sw - PANEL_WIDTH);
            panelPosition.y = Mathf.Clamp(panelPosition.y, 0, sh - PANEL_HEIGHT - 20);

            Rect panel = new Rect(panelPosition.x, panelPosition.y, PANEL_WIDTH, PANEL_HEIGHT);
            Rect header = new Rect(panel.x, panel.y, PANEL_WIDTH, HEADER_HEIGHT);

            // Dragging
            Event e = Event.current;
            if (e.type == EventType.MouseDown && header.Contains(e.mousePosition)) { isDraggingPanel = true; dragOffset = e.mousePosition - panelPosition; e.Use(); }
            else if (e.type == EventType.MouseUp) isDraggingPanel = false;
            else if (e.type == EventType.MouseDrag && isDraggingPanel) { panelPosition = e.mousePosition - dragOffset; e.Use(); SceneView.RepaintAll(); }

            // Panel background with border
            DrawRect(new Rect(panel.x - 2, panel.y - 2, panel.width + 4, panel.height + 4), BORDER_COLOR);
            DrawRect(panel, PANEL_BG);
            DrawRect(header, HEADER_BG);

            // Header
            GUI.Label(new Rect(header.x + 12, header.y + 7, header.width, 20), "⚙  WEAPON IK EDITOR",
                new GUIStyle { fontSize = 13, fontStyle = FontStyle.Bold, normal = { textColor = TEXT_BRIGHT } });

            float y = panel.y + HEADER_HEIGHT + 12;
            float x = panel.x + 12;
            float w = PANEL_WIDTH - 24;
            float bw = (w - 8) / 2;

            // Info section
            DrawSectionBox(x - 4, y, w + 8, 48);
            GUI.Label(new Rect(x, y + 8, w, 16), $"Weapon:  {wm.shooterWeapon.WeaponId}", LabelStyle(TEXT_BRIGHT, 11));
            GUI.Label(new Rect(x, y + 26, w, 16), $"Asset:  {wm.weaponIk?.name ?? "None"}", LabelStyle(TEXT_DIM, 10));
            y += 60;

            // Stance section
            DrawSectionLabel(x, ref y, "STANCE");
            DrawSectionBox(x - 4, y, w + 8, 40);

            if (DrawAccentButton(new Rect(x, y + 6, bw, 28), "HOLD", !isAimMode, ACCENT_GREEN))
            {
                isAimMode = false;
                SetAimMode(wm, false);
                CacheOriginalTransforms(wm.shooterWeapon);
            }
            if (DrawAccentButton(new Rect(x + bw + 8, y + 6, bw, 28), "AIM", isAimMode, ACCENT_BLUE))
            {
                isAimMode = true;
                SetAimMode(wm, true);
                CacheOriginalTransforms(wm.shooterWeapon);
            }
            y += 54;

            // Handle Mode section
            DrawSectionLabel(x, ref y, "HANDLE MODE");
            DrawSectionBox(x - 4, y, w + 8, 36);

            if (DrawAccentButton(new Rect(x, y + 6, bw, 24), "⊕ MOVE", handleMode == HandleMode.Move, ACCENT_BLUE))
                handleMode = HandleMode.Move;
            if (DrawAccentButton(new Rect(x + bw + 8, y + 6, bw, 24), "↻ ROTATE", handleMode == HandleMode.Rotate, ACCENT_BLUE))
                handleMode = HandleMode.Rotate;
            y += 50;

            // Targets section
            DrawSectionLabel(x, ref y, "SELECT TARGET");
            DrawSectionBox(x - 4, y, w + 8, 140);
            y += 6;

            y = DrawTargetButton(x, y, w, "Weapon", HandleTarget.Weapon, WEAPON_COLOR);
            y = DrawTargetButton(x, y, w, "Right Hand", HandleTarget.RightHand, RIGHT_HAND_COLOR);
            y = DrawTargetButton(x, y, w, "Left Hand", HandleTarget.LeftHand, LEFT_HAND_COLOR);
            y = DrawTargetButton(x, y, w, "Right Elbow", HandleTarget.RightElbow, HINT_COLOR);
            y = DrawTargetButton(x, y, w, "Left Elbow", HandleTarget.LeftElbow, HINT_COLOR);
            y += 14;

            // Action buttons
            DrawSectionLabel(x, ref y, "ACTIONS");
            DrawSectionBox(x - 4, y, w + 8, 90);
            y += 8;

            if (DrawActionButton(new Rect(x, y, bw, 32), "↺ RESET", ACCENT_RED))
                ResetTransforms(wm.shooterWeapon);
            if (DrawActionButton(new Rect(x + bw + 8, y, bw, 32), "✓ SAVE", ACCENT_GREEN))
            {
                SaveIK(wm, isAimMode);
                CacheOriginalTransforms(wm.shooterWeapon);
            }
            y += 42;

            if (DrawActionButton(new Rect(x, y, w, 28), "CLOSE EDITOR", BUTTON_HOVER, TEXT_DIM))
            {
                isEditMode = false;
                SetEditorMode(wm, false);
                SetAimModeRaw(wm, false); // Reset aim on close
                selectedHandle = HandleTarget.None;
                hasCachedOriginals = false;
            }

            if (Event.current.type == EventType.MouseMove) SceneView.RepaintAll();
        }

        private void DrawRect(Rect r, Color c) => EditorGUI.DrawRect(r, c);

        private void DrawSectionBox(float x, float y, float w, float h) => DrawRect(new Rect(x, y, w, h), SECTION_BG);

        private void DrawSectionLabel(float x, ref float y, string text)
        {
            GUI.Label(new Rect(x, y, 200, 14), text, LabelStyle(TEXT_DIM, 10, FontStyle.Bold));
            y += 18;
        }

        private GUIStyle LabelStyle(Color c, int size, FontStyle style = FontStyle.Normal) =>
            new GUIStyle { fontSize = size, fontStyle = style, normal = { textColor = c } };

        private bool DrawAccentButton(Rect r, string text, bool isSelected, Color accent)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            Color bg = isSelected ? Color.Lerp(BUTTON_BG, accent, 0.3f) : (hover ? BUTTON_HOVER : BUTTON_BG);

            DrawRect(r, bg);
            if (isSelected) DrawRect(new Rect(r.x, r.yMax - 3, r.width, 3), accent);
            else if (hover) DrawRect(new Rect(r.x, r.yMax - 2, r.width, 2), accent * 0.6f);

            if (hover || isSelected)
            {
                Color bc = isSelected ? accent * 0.8f : accent * 0.4f;
                DrawRect(new Rect(r.x, r.y, r.width, 1), bc);
                DrawRect(new Rect(r.x, r.y, 1, r.height), bc);
                DrawRect(new Rect(r.xMax - 1, r.y, 1, r.height), bc);
            }

            GUI.contentColor = isSelected ? TEXT_BRIGHT : (hover ? accent : TEXT_DIM);
            bool clicked = GUI.Button(r, text, ButtonStyle());
            GUI.contentColor = Color.white;
            return clicked;
        }

        private float DrawTargetButton(float x, float y, float w, string text, HandleTarget target, Color color)
        {
            Rect r = new Rect(x, y, w, 24);
            bool isSelected = selectedHandle == target;
            bool hover = r.Contains(Event.current.mousePosition);
            Color bg = isSelected ? Color.Lerp(BUTTON_BG, color, 0.25f) : (hover ? BUTTON_HOVER : BUTTON_BG);

            DrawRect(r, bg);
            DrawRect(new Rect(x + 8, y + 8, 8, 8), color);

            if (isSelected) { DrawRect(new Rect(r.x, r.yMax - 3, r.width, 3), color); DrawRect(new Rect(r.x, r.y, 3, r.height), color); }
            else if (hover) DrawRect(new Rect(r.x, r.yMax - 2, r.width, 2), color * 0.5f);

            GUI.contentColor = isSelected ? TEXT_BRIGHT : (hover ? color : TEXT_DIM);
            if (GUI.Button(r, "      " + text, ButtonStyle(TextAnchor.MiddleLeft))) { selectedHandle = target; SceneView.RepaintAll(); }
            GUI.contentColor = Color.white;
            return y + 26;
        }

        private bool DrawActionButton(Rect r, string text, Color accent, Color? textCol = null)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            DrawRect(r, hover ? Color.Lerp(BUTTON_BG, accent, 0.4f) : Color.Lerp(BUTTON_BG, accent, 0.15f));
            DrawRect(new Rect(r.x, r.yMax - 3, r.width, 3), hover ? accent : accent * 0.7f);
            if (hover) { DrawRect(new Rect(r.x, r.y, r.width, 1), accent * 0.6f); DrawRect(new Rect(r.x, r.y, 1, r.height), accent * 0.6f); DrawRect(new Rect(r.xMax - 1, r.y, 1, r.height), accent * 0.6f); }

            GUI.contentColor = textCol ?? (hover ? TEXT_BRIGHT : TEXT_BRIGHT * 0.85f);
            bool clicked = GUI.Button(r, text, ButtonStyle());
            GUI.contentColor = Color.white;
            return clicked;
        }

        private GUIStyle ButtonStyle(TextAnchor align = TextAnchor.MiddleCenter) =>
            new GUIStyle { fontSize = 11, fontStyle = FontStyle.Bold, alignment = align, normal = { textColor = TEXT_BRIGHT, background = null } };

        // Transforms
        private void CacheOriginalTransforms(ShooterWeapon s)
        {
            if (!s) return;
            originalPositions[0] = s.GunModel?.localPosition ?? Vector3.zero;
            originalPositions[1] = s.RightHand?.localPosition ?? Vector3.zero;
            originalPositions[2] = s.LeftHand?.localPosition ?? Vector3.zero;
            originalPositions[3] = s.RightHandHint?.localPosition ?? Vector3.zero;
            originalPositions[4] = s.LeftHandHint?.localPosition ?? Vector3.zero;
            originalRotations[0] = s.GunModel?.localRotation ?? Quaternion.identity;
            originalRotations[1] = s.RightHand?.localRotation ?? Quaternion.identity;
            originalRotations[2] = s.LeftHand?.localRotation ?? Quaternion.identity;
            originalRotations[3] = s.RightHandHint?.localRotation ?? Quaternion.identity;
            originalRotations[4] = s.LeftHandHint?.localRotation ?? Quaternion.identity;
            hasCachedOriginals = true;
        }

        private void ResetTransforms(ShooterWeapon s)
        {
            if (!hasCachedOriginals || !s) return;
            Undo.RecordObjects(new Object[] { s.GunModel, s.RightHand, s.LeftHand, s.RightHandHint, s.LeftHandHint }, "Reset IK");
            if (s.GunModel) { s.GunModel.localPosition = originalPositions[0]; s.GunModel.localRotation = originalRotations[0]; }
            if (s.RightHand) { s.RightHand.localPosition = originalPositions[1]; s.RightHand.localRotation = originalRotations[1]; }
            if (s.LeftHand) { s.LeftHand.localPosition = originalPositions[2]; s.LeftHand.localRotation = originalRotations[2]; }
            if (s.RightHandHint) { s.RightHandHint.localPosition = originalPositions[3]; s.RightHandHint.localRotation = originalRotations[3]; }
            if (s.LeftHandHint) { s.LeftHandHint.localPosition = originalPositions[4]; s.LeftHandHint.localRotation = originalRotations[4]; }
            SceneView.RepaintAll();
        }

        // Gizmos
        private void DrawGizmos(ShooterWeapon s)
        {
            DrawHandle(s.GunModel, WEAPON_COLOR, selectedHandle == HandleTarget.Weapon);
            DrawHandle(s.RightHand, RIGHT_HAND_COLOR, selectedHandle == HandleTarget.RightHand);
            DrawHandle(s.LeftHand, LEFT_HAND_COLOR, selectedHandle == HandleTarget.LeftHand);
            DrawHandle(s.RightHandHint, HINT_COLOR, selectedHandle == HandleTarget.RightElbow);
            DrawHandle(s.LeftHandHint, HINT_COLOR, selectedHandle == HandleTarget.LeftElbow);

            Handles.color = new Color(1, 1, 1, 0.15f);
            if (s.GunModel && s.RightHand) Handles.DrawLine(s.GunModel.position, s.RightHand.position, 1.5f);
            if (s.GunModel && s.LeftHand) Handles.DrawLine(s.GunModel.position, s.LeftHand.position, 1.5f);
            Handles.color = HINT_COLOR * 0.4f;
            if (s.RightHand && s.RightHandHint) Handles.DrawDottedLine(s.RightHand.position, s.RightHandHint.position, 3f);
            if (s.LeftHand && s.LeftHandHint) Handles.DrawDottedLine(s.LeftHand.position, s.LeftHandHint.position, 3f);
        }

        private void DrawHandle(Transform t, Color c, bool selected)
        {
            if (!t) return;
            float s = HandleUtility.GetHandleSize(t.position) * (selected ? 0.05f : 0.035f);
            Handles.color = selected ? Color.white : c;
            Handles.SphereHandleCap(0, t.position, Quaternion.identity, s, EventType.Repaint);
            if (selected) { Handles.color = c; Handles.DrawWireDisc(t.position, Camera.current.transform.forward, s * 1.4f); Handles.DrawWireDisc(t.position, Camera.current.transform.forward, s * 1.8f); }
        }

        private void DrawActiveHandle(ShooterWeapon s)
        {
            Transform t = selectedHandle switch { HandleTarget.Weapon => s.GunModel, HandleTarget.RightHand => s.RightHand, HandleTarget.LeftHand => s.LeftHand, HandleTarget.RightElbow => s.RightHandHint, HandleTarget.LeftElbow => s.LeftHandHint, _ => null };
            if (!t) return;

            EditorGUI.BeginChangeCheck();
            if (handleMode == HandleMode.Move) { Vector3 np = Handles.PositionHandle(t.position, t.rotation); if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(t, "Move"); t.position = np; } }
            else { Quaternion nr = Handles.RotationHandle(t.rotation, t.position); if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(t, "Rotate"); t.rotation = nr; } }
        }

        // WeaponManager control
        private void SetEditorMode(WeaponManager wm, bool on) =>
            typeof(WeaponManager).GetField("editorMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(wm, on);

        // Sets aimingMode without loading IK values (for cleanup)
        private void SetAimModeRaw(WeaponManager wm, bool aim) =>
            typeof(WeaponManager).GetField("aimingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(wm, aim);

        private void SetAimMode(WeaponManager wm, bool aim)
        {
            // Set aimingMode field
            typeof(WeaponManager).GetField("aimingMode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.SetValue(wm, aim);

            // Load the saved IK values from ScriptableObject
            LoadIKFromAsset(wm, aim);

            SceneView.RepaintAll();
        }

        private void LoadIKFromAsset(WeaponManager wm, bool loadAim)
        {
            var sw = wm.shooterWeapon;
            var ik = wm.weaponIk;
            if (!sw || !ik || !ik.TryGetWeapon(sw.WeaponId, out var item)) return;

            Undo.RecordObjects(new Object[] { sw.GunModel, sw.RightHand, sw.LeftHand, sw.RightHandHint, sw.LeftHandHint }, loadAim ? "Load Aim IK" : "Load Hold IK");

            if (loadAim)
            {
                if (sw.GunModel) { sw.GunModel.localPosition = item.aimTransform.position; sw.GunModel.localRotation = item.aimTransform.rotation; }
                if (sw.RightHand) { sw.RightHand.localPosition = item.rightHandAimIK.targetPos; sw.RightHand.localRotation = item.rightHandAimIK.targetRot; }
                if (sw.LeftHand) { sw.LeftHand.localPosition = item.leftHandAimIK.targetPos; sw.LeftHand.localRotation = item.leftHandAimIK.targetRot; }
                if (sw.RightHandHint) sw.RightHandHint.localPosition = item.rightHandAimIK.hintPos;
                if (sw.LeftHandHint) sw.LeftHandHint.localPosition = item.leftHandAimIK.hintPos;
            }
            else
            {
                if (sw.GunModel) { sw.GunModel.localPosition = item.holdTransform.position; sw.GunModel.localRotation = item.holdTransform.rotation; }
                if (sw.RightHand) { sw.RightHand.localPosition = item.rightHandIK.targetPos; sw.RightHand.localRotation = item.rightHandIK.targetRot; }
                if (sw.LeftHand) { sw.LeftHand.localPosition = item.leftHandIK.targetPos; sw.LeftHand.localRotation = item.leftHandIK.targetRot; }
                if (sw.RightHandHint) sw.RightHandHint.localPosition = item.rightHandIK.hintPos;
                if (sw.LeftHandHint) sw.LeftHandHint.localPosition = item.leftHandIK.hintPos;
            }

            // Update cached transforms for reset button
            CacheOriginalTransforms(sw);
        }

        private void SaveIK(WeaponManager wm, bool aim)
        {
            var sw = wm.shooterWeapon;
            var ik = wm.weaponIk;
            if (!sw || !ik || !ik.TryGetWeapon(sw.WeaponId, out var item)) return;

            Undo.RecordObject(ik, aim ? "Save Aim" : "Save Hold");

            if (aim)
            {
                item.aimTransform.position = sw.GunModel.localPosition; item.aimTransform.rotation = sw.GunModel.localRotation;
                item.rightHandAimIK.targetPos = sw.RightHand.localPosition; item.rightHandAimIK.targetRot = sw.RightHand.localRotation; item.rightHandAimIK.hintPos = sw.RightHandHint.localPosition;
                item.leftHandAimIK.targetPos = sw.LeftHand.localPosition; item.leftHandAimIK.targetRot = sw.LeftHand.localRotation; item.leftHandAimIK.hintPos = sw.LeftHandHint.localPosition;
            }
            else
            {
                item.holdTransform.position = sw.GunModel.localPosition; item.holdTransform.rotation = sw.GunModel.localRotation;
                item.rightHandIK.targetPos = sw.RightHand.localPosition; item.rightHandIK.targetRot = sw.RightHand.localRotation; item.rightHandIK.hintPos = sw.RightHandHint.localPosition;
                item.leftHandIK.targetPos = sw.LeftHand.localPosition; item.leftHandIK.targetRot = sw.LeftHand.localRotation; item.leftHandIK.hintPos = sw.LeftHandHint.localPosition;
            }

            EditorUtility.SetDirty(ik);
            AssetDatabase.SaveAssets();
            ik.InvalidateCache();
            Debug.Log($"<color=#4CAF50>[WeaponIK]</color> Saved <b>{(aim ? "Aim" : "Hold")} IK</b>");
        }
    }
}
#endif