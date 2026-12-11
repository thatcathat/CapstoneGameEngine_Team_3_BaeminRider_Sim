using UnityEngine;

namespace DeliveryRider
{
    public abstract partial class DebtScene
    {
        // A copy of a game model acting on the stage: a moment of one of its own clips, and on top of it hands and feet
        // brought to a place, the head nodding and the back bending (Tools/IncidentViewer/intro-rig.js). Limb 0 is the
        // left one, 1 the right one. Positive angles lean, nod and turn the way they do in the preview.
        protected sealed class Performer
        {
            public struct Limb { public int side; public Transform upper, lower, end, toe; }

            public readonly Transform head, spine;
            public readonly Limb[] arms = new Limb[2], legs = new Limb[2];
            public readonly float hip;
            public Vector3 forward, left;
            private readonly Transform root, body;
            private readonly Animator animator;
            private readonly Quaternion stage; // Yaws and ways count from the set it stands on.
            private readonly Transform[] bones;
            private readonly Quaternion[] sampled;
            private readonly float reach;
            private readonly Renderer[] parts;
            private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
            private readonly Transform[] skeleton;
            private readonly Quaternion[] otherTurns;
            private readonly Vector3[] otherPlaces;
            private int state;
            private float clipSeconds = 1f;

            // The model must stand in a switched-off parent, so none of its scripts has run.
            public Performer(Transform root, Transform body, GameObject model)
            {
                this.root = root;
                this.body = body;
                stage = root.parent.rotation;
                Strip(model);
                model.SetActive(true);
                root.gameObject.SetActive(true);
                animator = model.GetComponentInChildren<Animator>(true);
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.speed = 0f;
                parts = model.GetComponentsInChildren<Renderer>(true);
                foreach (var part in parts) if (part is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
                Transform Bone(HumanBodyBones bone) => animator.GetBoneTransform(bone);
                head = Bone(HumanBodyBones.Head);
                spine = Bone(HumanBodyBones.Chest);
                if (spine == null) spine = Bone(HumanBodyBones.Spine);
                arms[0] = new Limb { side = 1, upper = Bone(HumanBodyBones.LeftUpperArm), lower = Bone(HumanBodyBones.LeftLowerArm), end = Bone(HumanBodyBones.LeftHand) };
                arms[1] = new Limb { side = -1, upper = Bone(HumanBodyBones.RightUpperArm), lower = Bone(HumanBodyBones.RightLowerArm), end = Bone(HumanBodyBones.RightHand) };
                legs[0] = new Limb { side = 1, upper = Bone(HumanBodyBones.LeftUpperLeg), lower = Bone(HumanBodyBones.LeftLowerLeg), end = Bone(HumanBodyBones.LeftFoot), toe = Bone(HumanBodyBones.LeftToes) };
                legs[1] = new Limb { side = -1, upper = Bone(HumanBodyBones.RightUpperLeg), lower = Bone(HumanBodyBones.RightLowerLeg), end = Bone(HumanBodyBones.RightFoot), toe = Bone(HumanBodyBones.RightToes) };
                bones = new Transform[14];
                bones[0] = head;
                bones[1] = spine;
                for (int i = 0; i < 2; i++)
                {
                    bones[2 + i * 6] = arms[i].upper;
                    bones[3 + i * 6] = arms[i].lower;
                    bones[4 + i * 6] = arms[i].end;
                    bones[5 + i * 6] = legs[i].upper;
                    bones[6 + i * 6] = legs[i].lower;
                    bones[7 + i * 6] = legs[i].end;
                }
                skeleton = animator.GetComponentsInChildren<Transform>(true);
                otherTurns = new Quaternion[skeleton.Length];
                otherPlaces = new Vector3[skeleton.Length];
                sampled = new Quaternion[bones.Length];
                for (int i = 0; i < bones.Length; i++) sampled[i] = bones[i].localRotation;
                Begin(IdleState, 0f, root.position, 0f);
                hip = legs[0].upper.position.y - root.position.y;
                reach = Vector3.Distance(arms[0].upper.position, arms[0].lower.position) + Vector3.Distance(arms[0].lower.position, arms[0].end.position);
            }

            // Only the look and the animation stay.
            public static void Strip(GameObject model)
            {
                var scripts = model.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = scripts.Length - 1; i >= 0; i--) if (scripts[i] != null) DestroyImmediate(scripts[i]);
                foreach (var joint in model.GetComponentsInChildren<Joint>(true)) DestroyImmediate(joint);
                foreach (var shape in model.GetComponentsInChildren<Collider>(true)) DestroyImmediate(shape);
                foreach (var mass in model.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(mass);
                DistanceAnimation.RestoreCopiedVisuals(model);
            }

            public void Show(bool shown) { if (root.gameObject.activeSelf != shown) root.gameObject.SetActive(shown); }

            // Back to the clip's own pose at this second, standing here. The limbs are moved after this.
            public void Begin(int clip, float seconds, Vector3 position, float yaw, float lift = 0f, float pitch = 0f, float roll = 0f, float wide = 1f, float tall = 1f)
            {
                for (int i = 0; i < bones.Length; i++) bones[i].localRotation = sampled[i];
                forward = stage * Along(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                left = stage * Along(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));
                root.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
                body.localPosition = Vector3.up * lift;
                body.localRotation = Spin(pitch, Vector3.right) * Spin(-roll, Vector3.forward);
                body.localScale = new Vector3(wide, tall, wide);
                Sample(clip, seconds);
                for (int i = 0; i < bones.Length; i++) sampled[i] = bones[i].localRotation;
                head.localScale = Vector3.one;
            }

            // Right after Begin: that much of another clip's pose in place of the first one's.
            public void MixIn(int clip, float seconds, float share)
            {
                if (share <= 0f) return;
                for (int i = 1; i < skeleton.Length; i++) { otherTurns[i] = skeleton[i].localRotation; otherPlaces[i] = skeleton[i].localPosition; }
                Sample(clip, seconds);
                for (int i = 1; i < skeleton.Length; i++)
                {
                    skeleton[i].localRotation = Quaternion.Slerp(otherTurns[i], skeleton[i].localRotation, share);
                    skeleton[i].localPosition = Vector3.Lerp(otherPlaces[i], skeleton[i].localPosition, share);
                }
                for (int i = 0; i < bones.Length; i++) sampled[i] = bones[i].localRotation;
            }

            private void Sample(int clip, float seconds)
            {
                if (state != clip)
                {
                    state = clip;
                    animator.Play(clip, 0, 0f);
                    animator.Update(0f);
                    var playing = animator.GetCurrentAnimatorClipInfo(0);
                    clipSeconds = playing.Length > 0 && playing[0].clip != null ? Mathf.Max(.01f, playing[0].clip.length) : 1f;
                }
                animator.Play(clip, 0, Mathf.Repeat(seconds / clipSeconds, 1f));
                animator.Update(0f);
            }

            // The preview turns counter-clockwise about its axes; mirrored into Unity that is the negative angle.
            private static void Tilt(Transform bone, Vector3 axis, float radians) => bone.rotation = Spin(-radians, axis) * bone.rotation;
            public void Bow(float radians) => Tilt(spine, left, radians);
            public void Nod(float radians, float turn = 0f, float roll = 0f)
            {
                Tilt(head, left, radians);
                Tilt(head, Vector3.up, turn);
                Tilt(head, forward, roll);
            }

            private static void Aim(Transform bone, Transform child, Vector3 direction, float weight)
                => bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(child.position - bone.position, direction), weight) * bone.rotation;

            // Two bones reach the target; the middle joint points toward bend.
            public void Reach(in Limb limb, Vector3 target, Vector3 bend, float weight = 1f)
            {
                if (weight <= 0f) return;
                Vector3 from = limb.upper.position, middle = limb.lower.position, way = target - from;
                float first = Vector3.Distance(middle, from), second = Vector3.Distance(limb.end.position, middle);
                float length = Mathf.Clamp(way.magnitude, Mathf.Abs(first - second) + .02f, (first + second) * .985f);
                way.Normalize();
                float along = (first * first - second * second + length * length) / (2f * length);
                var outward = Vector3.ProjectOnPlane(bend, way).normalized;
                Aim(limb.upper, limb.lower, way * along + outward * Mathf.Sqrt(Mathf.Max(0f, first * first - along * along)), weight);
                Aim(limb.lower, limb.end, from + way * length - limb.lower.position, weight);
            }

            public void Hand(int i, Vector3 target, float weight = 1f) => Reach(arms[i], target, left * arms[i].side - Vector3.up * .75f, weight);

            // Seen from the shoulder in arm lengths: outward, up, forward.
            public void Arm(int i, float outward, float up, float ahead, float weight = 1f)
                => Hand(i, arms[i].upper.position + (left * (arms[i].side * outward) + Vector3.up * up + forward * ahead) * reach, weight);

            public void Foot(int i, Vector3 target, float weight = 1f) => Reach(legs[i], target, forward + left * (legs[i].side * .15f), weight);

            public void Kneel()
            {
                foreach (var leg in legs)
                {
                    var target = leg.upper.position - forward * .1f + left * (leg.side * .03f);
                    target.y = root.position.y + .09f;
                    Reach(leg, target, forward + left * (leg.side * .25f));
                    if (leg.toe != null) Aim(leg.end, leg.toe, -forward - Vector3.up * .15f, 1f);
                }
            }

            // The head bone's own axes look straight out of the face (at rest it stands exactly as the model does). An idle
            // clip must not set this: the rider's starts with the head tipped back.
            public Vector3 HeadWay(float x, float y, float z) => head.rotation * new Vector3(-x, y, z);
            public Vector3 OnHead(float x, float y, float z) => head.position + HeadWay(x, y, z) * head.localScale.x;

            // A prop built to face the viewer, worn on the head; leaning forward by tilt.
            public Quaternion HeadTurn(float tilt = 0f) => head.rotation * Quaternion.AngleAxis(180f, Vector3.up) * Turn(tilt, 0f, 0f);

            // Stands with the toes pointing along way.
            public void Toes(int i, Vector3 way, float weight = 1f) { if (legs[i].toe != null) Aim(legs[i].end, legs[i].toe, way, weight); }

            // Shows or hides one part of the model, such as the eyes under another pair.
            public void ShowPart(string label, bool shown)
            {
                foreach (var part in parts) if (part != null && part.name == label && part.enabled != shown) part.enabled = shown;
            }

            // Blood rushes to the face and hands, or leaves them.
            public void Redden(float share, float pale = 0f)
            {
                foreach (var part in parts)
                {
                    if (part == null) continue;
                    var skins = part.sharedMaterials;
                    for (int i = 0; i < skins.Length; i++)
                    {
                        if (skins[i] == null || !skins[i].name.StartsWith("Skin") || !skins[i].HasProperty(BaseColorId)) continue;
                        block.Clear();
                        block.SetColor(BaseColorId, Color.Lerp(Color.Lerp(skins[i].GetColor(BaseColorId), new Color(1f, .23f, .13f), share), new Color(.81f, .84f, .89f), pale));
                        part.SetPropertyBlock(block, i);
                    }
                }
            }
        }
    }
}
