using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    // Physics proxies stay at unit scale, outside the animated FBX hierarchy (whose import scale can be 100x).
    // Only a character's first knockdown builds them. The existing owner still decides hit, landing and recovery rules.
    [DefaultExecutionOrder(500)]
    public sealed class CharacterRagdoll : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField, Min(0.05f)] private float recoverySeconds = 0.55f;
        [SerializeField, Min(0f)] private float tumbleSpeed = 3.5f;
        private const float MaximumSpeed = 40f;
        private const float MaximumSpin = 12f;
        private const float MaximumAnchorGap = 0.5f;
        private static readonly HumanBodyBones[] BoneIds = {
            HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg
        };
        private static readonly HumanBodyBones[] EndIds = {
            HumanBodyBones.Spine, HumanBodyBones.Neck, HumanBodyBones.LastBone,
            HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot
        };
        private static readonly int[] Parents = { -1, 0, 1, 1, 3, 1, 5, 0, 7, 0, 9 };
        private static readonly float[] Radii = { 0.13f, 0.15f, 0.11f, 0.065f, 0.055f, 0.065f, 0.055f, 0.09f, 0.07f, 0.09f, 0.07f };
        private Transform[] bones, poseBones;
        private Vector3[] restPositions, recoveryPositions;
        private Quaternion[] restRotations, recoveryRotations;
        private Vector3[] startPositions;
        private Quaternion[] startRotations;
        private Rigidbody[] bodies;
        private CharacterJoint[] joints;
        private readonly List<Collider> shapes = new List<Collider>(13);
        private readonly List<int> shapeBones = new List<int>(13);
        private readonly Vector3[] previousVisualPositions = new Vector3[13];
        private readonly Quaternion[] previousVisualRotations = new Quaternion[13];
        private readonly Collider[] visualOverlaps = new Collider[32];
        private readonly RaycastHit[] visualCastHits = new RaycastHit[32];
        private Vector3 visualContactOffset;
        private bool hasVisualContacts, protectRecovery;
        private Collider[] ownerShapes;
        private readonly RaycastHit[] groundHits = new RaycastHit[24];
        private SkinnedMeshRenderer[] skins;
        private bool[] skinUpdates;
        private bool[] ownerShapeStates;
        private GameObject physicsRoot;
        private Rigidbody ownerBody;
        private TrafficPedestrian walker;
        private bool active, wasKinematic, animationWasEnabled, visualOnly;
        private float recoveryBlendSeconds;
        private Vector3 visualVelocity;
        private CollisionDetectionMode ownerCollisionMode;
        private Vector3 hipsOffset;
        private Vector3 lastVelocity;
        private float bodyScale;
        private float recoveringSince = -1f;
        public Component Owner { get; private set; }
        public bool IsActive => active;
        public Vector3 Velocity => active && bodies != null && bodies[0] != null ? bodies[0].linearVelocity : Vector3.zero;
        public void Configure(Animator value) => animator = value;

        public bool Begin(Component owner, Rigidbody root) => BeginCore(owner, root, false);

        // The player capsule remains authoritative. Only the displayed skeleton goes limp.
        public bool BeginVisual(Component owner, Rigidbody root) => BeginCore(owner, root, true);

        private bool BeginCore(Component owner, Rigidbody root, bool driven)
        {
            if (animator == null || !animator.isHuman || owner == null || root == null) return false;
            if (active) return true;
            Owner = owner; ownerBody = root; walker = owner as TrafficPedestrian;
            if (!Prepare()) return false;
            visualOnly = driven;
            visualContactOffset = Vector3.zero;
            hasVisualContacts = protectRecovery = false;
            recoveringSince = -1f;
            // Capture once before touching any physics state. Rigidbody teleports do not immediately
            // update Transform, so anchors must not mix a new body pose with an old Transform pose.
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) return false;
                startPositions[i] = bones[i].position; startRotations[i] = bones[i].rotation;
                if (!Finite(startPositions[i]) || !Finite(startRotations[i])) return false;
            }
            var velocity = Finite(root.linearVelocity) ? Vector3.ClampMagnitude(root.linearVelocity, MaximumSpeed) : Vector3.zero;
            var spin = Finite(root.angularVelocity) ? root.angularVelocity : Vector3.zero;
            spin = Vector3.ClampMagnitude(spin + Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(velocity, Vector3.up).normalized) * tumbleSpeed, MaximumSpin);
            hipsOffset = startPositions[0] - root.position;
            lastVelocity = visualVelocity = velocity;
            wasKinematic = root.isKinematic; ownerCollisionMode = root.collisionDetectionMode;
            animationWasEnabled = animator.enabled;
            animator.enabled = false;
            for (int i = 0; i < skins.Length; i++)
            { skinUpdates[i] = skins[i].updateWhenOffscreen; skins[i].updateWhenOffscreen = true; }
            if (!visualOnly)
            {
                root.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                root.isKinematic = true;
                for (int i = 0; i < ownerShapes.Length; i++)
                { ownerShapeStates[i] = ownerShapes[i].enabled; ownerShapes[i].enabled = false; }
            }
            for (int i = 0; i < bodies.Length; i++)
            {
                bodies[i].isKinematic = true; bodies[i].detectCollisions = false;
                if (joints[i] != null) joints[i].connectedBody = null;
            }
            for (int i = 0; i < bodies.Length; i++)
            {
                var body = bodies[i];
                body.transform.SetPositionAndRotation(startPositions[i], startRotations[i]);
                body.position = startPositions[i]; body.rotation = startRotations[i];
            }
            // Reconnect from the current animated pose, so each fall starts with matching joint anchors.
            for (int i = 1; i < joints.Length; i++)
            {
                var joint = joints[i]; int parent = Parents[i];
                joint.connectedBody = bodies[parent];
                joint.anchor = Vector3.zero;
                joint.connectedAnchor = Quaternion.Inverse(startRotations[parent]) * (startPositions[i] - startPositions[parent]);
            }
            physicsRoot.SetActive(true);
            // An enabled shape is required for ComputePenetration. For the visual rig,
            // detectCollisions stays false, so the shapes are not in gameplay simulation or queries.
            foreach (var shape in shapes) shape.enabled = true;
            for (int i = 0; i < bodies.Length; i++)
            {
                var body = bodies[i];
                body.detectCollisions = !visualOnly;
                if (visualOnly && i == 0) continue;
                body.isKinematic = false;
                body.linearVelocity = Vector3.ClampMagnitude(velocity + Vector3.Cross(spin, body.worldCenterOfMass - root.worldCenterOfMass), MaximumSpeed);
                body.angularVelocity = spin; body.WakeUp();
            }
            // Reapply after activation and collision detection are enabled, including on reused rigs.
            // The owner colliders stay disabled until every proxy has been disabled again in End.
            if (!visualOnly)
                for (int i = 0; i < shapes.Count; i++)
                    for (int j = i + 1; j < shapes.Count; j++) Physics.IgnoreCollision(shapes[i], shapes[j]);
            active = true; return true;
        }

        private bool Prepare()
        {
            if (poseBones == null)
            {
                poseBones = animator.GetComponentsInChildren<Transform>(true);
                restPositions = new Vector3[poseBones.Length]; restRotations = new Quaternion[poseBones.Length];
                recoveryPositions = new Vector3[poseBones.Length]; recoveryRotations = new Quaternion[poseBones.Length];
                skins = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true); skinUpdates = new bool[skins.Length];
                for (int i = 0; i < poseBones.Length; i++)
                { restPositions[i] = poseBones[i].localPosition; restRotations[i] = poseBones[i].localRotation; }
            }
            if (bodies != null && physicsRoot != null) return true;
            // A scene teardown can destroy the separate physics root before its owner. If the
            // owner survives, discard those destroyed proxies before the next knockdown.
            shapes.Clear(); shapeBones.Clear();
            bones = new Transform[BoneIds.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = animator.GetBoneTransform(BoneIds[i]);
                if (i == 1 && bones[i] == null) bones[i] = animator.GetBoneTransform(HumanBodyBones.Spine);
                if (bones[i] == null) return false;
            }
            var own = new List<Collider>();
            foreach (var collider in ownerBody.GetComponentsInChildren<Collider>(true))
                if (collider.attachedRigidbody == ownerBody) own.Add(collider);
            ownerShapes = own.ToArray(); ownerShapeStates = new bool[ownerShapes.Length];
            physicsRoot = new GameObject(Owner.name + "_Ragdoll");
            SceneManager.MoveGameObjectToScene(physicsRoot, Owner.gameObject.scene);
            physicsRoot.SetActive(false);
            bodies = new Rigidbody[bones.Length]; joints = new CharacterJoint[bones.Length];
            startPositions = new Vector3[bones.Length]; startRotations = new Quaternion[bones.Length];
            float scale = Mathf.Clamp(Vector3.Distance(bones[0].position, bones[2].position) / 0.65f, 0.5f, 2f);
            bodyScale = scale;
            for (int i = 0; i < bodies.Length; i++)
            {
                var go = new GameObject(BoneIds[i].ToString()); go.layer = Owner.gameObject.layer;
                go.transform.SetParent(physicsRoot.transform, false);
                go.transform.SetPositionAndRotation(bones[i].position, bones[i].rotation);
                var body = go.AddComponent<Rigidbody>(); bodies[i] = body;
                body.isKinematic = true; body.detectCollisions = false;
                body.mass = i < 2 ? 6f : i == 2 ? 2f : i >= 7 ? 3f : 1.5f;
                body.linearDamping = 0.08f; body.angularDamping = 0.3f;
                body.maxLinearVelocity = MaximumSpeed; body.maxAngularVelocity = MaximumSpin; body.maxDepenetrationVelocity = 3f;
                body.solverIterations = 8; body.solverVelocityIterations = 2;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var endpoint = EndIds[i] != HumanBodyBones.LastBone ? animator.GetBoneTransform(EndIds[i]) : null;
                var delta = endpoint != null ? endpoint.position - bones[i].position : transform.up * (0.19f * scale);
                var local = Quaternion.Inverse(bones[i].rotation) * delta;
                int axis = Mathf.Abs(local.x) > Mathf.Abs(local.y) ? 0 : 1;
                if (Mathf.Abs(local.z) > Mathf.Abs(local[axis])) axis = 2;
                var capsule = go.AddComponent<CapsuleCollider>();
                capsule.direction = axis; capsule.center = local * 0.5f;
                capsule.radius = Radii[i] * scale;
                capsule.height = Mathf.Max(capsule.radius * 2f, delta.magnitude * 0.85f);
                capsule.contactOffset = 0.005f; capsule.enabled = false; shapes.Add(capsule); shapeBones.Add(i);
                if (i == 8 || i == 10)
                {
                    var foot = go.AddComponent<SphereCollider>(); foot.radius = 0.08f * scale;
                    foot.center = local + Quaternion.Inverse(bones[i].rotation) * (Vector3.down * 0.02f * scale);
                    foot.enabled = false; shapes.Add(foot); shapeBones.Add(i);
                }
                go.AddComponent<RagdollBody>().Configure(this);
                if (i == 0) continue;
                var joint = go.AddComponent<CharacterJoint>(); joints[i] = joint;
                joint.connectedBody = bodies[Parents[i]]; joint.autoConfigureConnectedAnchor = false;
                joint.anchor = Vector3.zero;
                joint.connectedAnchor = joint.connectedBody.transform.InverseTransformPoint(go.transform.position);
                var axisWorld = i == 8 || i == 10 ? transform.right : Vector3.Cross(delta.normalized, transform.forward);
                if (axisWorld.sqrMagnitude < 0.01f) axisWorld = transform.right;
                joint.axis = go.transform.InverseTransformDirection(axisWorld.normalized);
                var swing = Vector3.Cross(axisWorld, delta);
                if (swing.sqrMagnitude < 0.01f) swing = transform.forward;
                joint.swingAxis = go.transform.InverseTransformDirection(swing.normalized);
                joint.lowTwistLimit = new SoftJointLimit { limit = -65f };
                joint.highTwistLimit = new SoftJointLimit { limit = 80f };
                joint.swing1Limit = new SoftJointLimit { limit = i == 3 || i == 5 ? 110f : 45f };
                joint.swing2Limit = new SoftJointLimit { limit = 40f };
                joint.enableProjection = true; joint.projectionDistance = 0.05f; joint.projectionAngle = 15f;
                joint.enableCollision = false;
            }
            return true;
        }

        // Thrown again while already falling (growth tree ◆ 연쇄 펀치: a burst throws the flier on): every limb takes it.
        public void Throw(Vector3 velocity)
        {
            if (!active || bodies == null) return;
            velocity = Vector3.ClampMagnitude(velocity, MaximumSpeed);
            foreach (var body in bodies) if (body != null && !body.isKinematic) body.linearVelocity = velocity;
        }

        public bool VisualOnBack(Vector3 up)
        {
            if (!active || !visualOnly || !HasValidPhysicsPose()) return false;
            var shoulders = bodies[5].position - bodies[3].position;
            var torsoUp = bodies[2].position - bodies[0].position;
            return Vector3.Dot(Vector3.Cross(shoulders, torsoUp), up) > 0f;
        }

        public void GuideVisual(Vector3 position, Quaternion rotation, Vector3 velocity,
            bool grounded, Vector3 groundPoint, Vector3 groundNormal)
        {
            if (!active || !visualOnly || !HasValidPhysicsPose()) return;
            float dt = Time.fixedDeltaTime;
            var anchor = bodies[0];
            // A teleport is not a physical flail. Keep all joint offsets on a large correction.
            var jump = position - anchor.position;
            if (jump.sqrMagnitude > 2.25f)
                foreach (var body in bodies) body.position += jump;
            anchor.MovePosition(position);
            anchor.MoveRotation(Quaternion.RotateTowards(anchor.rotation, rotation, 430f * dt));
            var change = Vector3.ClampMagnitude(velocity - visualVelocity, 10f);
            visualVelocity = velocity;
            for (int i = 1; i < bodies.Length; i++)
            {
                var body = bodies[i];
                if (change.sqrMagnitude > .16f)
                    body.AddForce(change * (i < 3 ? .60f : .42f), ForceMode.VelocityChange);
                if (!grounded) continue;
                // Contact against the motor's measured support plane, without generating gameplay collisions.
                float penetration = Radii[i] * bodyScale - Vector3.Dot(body.worldCenterOfMass - groundPoint, groundNormal);
                if (penetration <= 0f) continue;
                float towardPlane = Mathf.Min(0f, Vector3.Dot(body.linearVelocity, groundNormal));
                body.AddForce(groundNormal * Mathf.Min(85f, 185f * penetration - 15f * towardPlane), ForceMode.Acceleration);
            }
        }

        public void SyncOwner()
        {
            if (!active || visualOnly || ownerBody == null) return;
            if (!HasValidPhysicsPose()) { AbortFall(); return; }
            lastVelocity = bodies[0].linearVelocity;
            ownerBody.position = bodies[0].position - hipsOffset;
        }
        private static bool Finite(Vector3 value)
            => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
        private static bool Finite(Quaternion value)
            => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z) && float.IsFinite(value.w);
        private bool HasValidPhysicsPose()
        {
            if (physicsRoot == null || bodies == null) return false;
            for (int i = 0; i < bodies.Length; i++)
            {
                var body = bodies[i];
                if (body == null || bones[i] == null || !Finite(body.position) || !Finite(body.rotation)
                    || !Finite(body.linearVelocity) || !Finite(body.angularVelocity)) return false;
                if (i == 0) continue;
                var joint = joints[i]; var parent = bodies[Parents[i]];
                if (joint == null || joint.connectedBody != parent) return false;
                var anchor = parent.position + parent.rotation * joint.connectedAnchor;
                if ((body.position - anchor).sqrMagnitude > MaximumAnchorGap * MaximumAnchorGap * bodyScale * bodyScale) return false;
            }
            return true;
        }
        private void AbortFall()
        {
            var velocity = lastVelocity;
            bool wasVisual = visualOnly;
            End(true);
            if (wasVisual) return;
            // Continue the owner's ordinary flight/recovery rather than leaving its collider off.
            if (ownerBody != null && !ownerBody.isKinematic) ownerBody.linearVelocity = velocity;
        }
        private void FixedUpdate()
        {
            // Stop an invalid rig before it reaches the next physics step or the rendered skeleton.
            if (active && !HasValidPhysicsPose()) AbortFall();
        }
        private void CopyPhysicsPose()
        {
            bones[0].SetPositionAndRotation(bodies[0].transform.position, bodies[0].transform.rotation);
            // Translating each limb independently stretches the skinned mesh when the solver has
            // even a temporary anchor error. Only the hips translate; descendants keep bone lengths.
            for (int i = 1; i < bones.Length; i++) bones[i].rotation = bodies[i].transform.rotation;
        }
        // The motor owns gameplay collision. Constrain the displayed skeleton only, using
        // the same primitive shapes as the rig and leaving the proxies out of collision callbacks.
        private void ConstrainVisualPose()
        {
            var scene = ownerBody.gameObject.scene.GetPhysicsScene();
            const float skin = 0.015f;
            var offset = Vector3.MoveTowards(visualContactOffset, Vector3.zero, 4f * Time.deltaTime);
            for (int pass = 0; pass < 4; pass++)
            {
                Vector3 correction = Vector3.zero;
                for (int i = 0; i < shapes.Count; i++)
                {
                    var shape = shapes[i];
                    var bone = bones[shapeBones[i]];
                    Vector3 position = bone.position + offset;
                    Quaternion rotation = bone.rotation;
                    GetVisualCapsule(shape, position, rotation, out var a, out var b, out var radius);
                    if (pass == 0 && hasVisualContacts)
                    {
                        // An overlap alone would miss a thin wall already crossed by a fast limb.
                        GetVisualCapsule(shape, previousVisualPositions[i], previousVisualRotations[i],
                            out var oldA, out var oldB, out _);
                        var travel = (a + b - oldA - oldB) * 0.5f;
                        float length = travel.magnitude;
                        if (length > skin && length < 1.5f)
                        {
                            var direction = travel / length;
                            int hits = scene.CapsuleCast(oldA, oldB, radius, direction, visualCastHits, length,
                                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                            for (int j = 0; j < hits; j++)
                            {
                                var hit = visualCastHits[j];
                                if (!IsVisualSurface(hit.collider)) continue;
                                float approach = -Vector3.Dot(direction, hit.normal);
                                if (approach <= .05f || hit.distance <= 0f) continue;
                                var push = hit.normal * ((length - hit.distance) * approach + skin);
                                if (push.sqrMagnitude > correction.sqrMagnitude) correction = push;
                            }
                        }
                    }
                    int count = scene.OverlapCapsule(a, b, radius + skin, visualOverlaps,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    for (int j = 0; j < count; j++)
                    {
                        var surface = visualOverlaps[j];
                        if (!IsVisualSurface(surface)) continue;
                        if (!Physics.ComputePenetration(shape, position, rotation, surface,
                                surface.transform.position, surface.transform.rotation, out var normal, out var depth))
                            continue;
                        var push = normal * (depth + skin);
                        if (push.sqrMagnitude > correction.sqrMagnitude) correction = push;
                    }
                }
                if (correction.sqrMagnitude < 0.000001f) break;
                offset += correction;
            }
            bones[0].position += offset; // Move the intact pose, without stretching its joints.
            for (int i = 0; i < shapes.Count; i++)
            {
                var bone = bones[shapeBones[i]];
                previousVisualPositions[i] = bone.position;
                previousVisualRotations[i] = bone.rotation;
            }
            visualContactOffset = offset;
            hasVisualContacts = true;
        }
        private bool IsVisualSurface(Collider collider)
            => collider != null && !collider.isTrigger && !collider.transform.IsChildOf(ownerBody.transform)
                && (collider.attachedRigidbody == null ||
                    (collider.attachedRigidbody.isKinematic && HazardPhysics.IsBuildingOrBarrier(collider)));

        private static void GetVisualCapsule(Collider shape, Vector3 position, Quaternion rotation,
            out Vector3 a, out Vector3 b, out float radius)
        {
            if (shape is CapsuleCollider capsule)
            {
                var center = position + rotation * capsule.center;
                var axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;
                Vector3 extent = rotation * axis * Mathf.Max(0f, .5f * capsule.height - capsule.radius);
                a = center - extent; b = center + extent; radius = capsule.radius;
                return;
            }
            var sphere = (SphereCollider)shape;
            a = b = position + rotation * sphere.center;
            radius = sphere.radius;
        }

        private void StandRootOnGround()
        {
            if (ownerBody == null) return;
            var capsule = ownerBody.GetComponent<CapsuleCollider>();
            if (capsule == null) return;
            var origin = bodies[0].position + Vector3.up;
            int count = ownerBody.gameObject.scene.GetPhysicsScene().Raycast(origin, Vector3.down, groundHits,
                4f, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity, height = ownerBody.position.y;
            var feet = ownerBody.transform.TransformVector(capsule.center - Vector3.up * (capsule.height * 0.5f));
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.rigidbody != null || hit.normal.y < 0.6f || hit.distance >= best) continue;
                best = hit.distance; height = hit.point.y - feet.y + 0.01f;
            }
            ownerBody.position = new Vector3(ownerBody.position.x, height, ownerBody.position.z);
        }
        public void End(bool immediate)
        {
            if (!active)
            {
                if (immediate)
                {
                    recoveringSince = -1f;
                    if (protectRecovery) DisableShapeQueries();
                    protectRecovery = false;
                }
                return;
            }
            bool valid = HasValidPhysicsPose();
            // Stop callbacks/repeated End calls before disabling or restoring any objects.
            active = false;
            recoveringSince = -1f;
            if (!valid) immediate = true;
            if (!immediate && !visualOnly) StandRootOnGround();
            // Capture the get-up pose relative to the restored owner, not its previous physics frame.
            if (!visualOnly && ownerBody != null) ownerBody.transform.position = ownerBody.position;
            if (valid)
            {
                CopyPhysicsPose();
                if (visualOnly && !immediate) ConstrainVisualPose();
            }
            protectRecovery = visualOnly && !immediate;
            for (int i = 0; i < poseBones.Length; i++)
            {
                var node = poseBones[i];
                if (node == null) continue;
                recoveryPositions[i] = node.localPosition; recoveryRotations[i] = node.localRotation;
            }
            for (int i = 0; i < bodies.Length; i++)
            {
                var body = bodies[i];
                if (body == null) continue;
                if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
                body.isKinematic = true; body.detectCollisions = false;
            }
            if (!protectRecovery) DisableShapeQueries();
            if (!visualOnly && ownerBody != null)
            {
                ownerBody.isKinematic = wasKinematic;
                ownerBody.collisionDetectionMode = ownerCollisionMode;
                if (!ownerBody.isKinematic) ownerBody.linearVelocity = ownerBody.angularVelocity = Vector3.zero;
            }
            if (!visualOnly)
                for (int i = 0; i < ownerShapes.Length; i++) if (ownerShapes[i] != null) ownerShapes[i].enabled = ownerShapeStates[i];
            for (int i = 0; i < poseBones.Length; i++)
            { if (poseBones[i] != null) { poseBones[i].localPosition = restPositions[i]; poseBones[i].localRotation = restRotations[i]; } }
            for (int i = 0; i < skins.Length; i++) if (skins[i] != null) skins[i].updateWhenOffscreen = skinUpdates[i];
            if (animator != null) animator.enabled = animationWasEnabled;
            if (!visualOnly && valid && gameObject.activeInHierarchy && animator != null && animator.enabled)
            { animator.Rebind(); animator.Play("Base Layer.Idle", 0, 0f); animator.Update(0f); }
            recoveryBlendSeconds = visualOnly ? .18f : recoverySeconds;
            visualOnly = false;
            recoveringSince = immediate ? -1f : Time.time;
        }
        private void DisableShapeQueries()
        {
            foreach (var shape in shapes) if (shape != null) shape.enabled = false;
            if (physicsRoot != null) physicsRoot.SetActive(false);
        }
        private void LateUpdate()
        {
            if (active)
            {
                if (!HasValidPhysicsPose()) AbortFall();
                else
                {
                    CopyPhysicsPose();
                    if (visualOnly) ConstrainVisualPose();
                }
                return;
            }
            if (recoveringSince < 0f) return;
            float t = Mathf.SmoothStep(0f, 1f, (Time.time - recoveringSince) / recoveryBlendSeconds);
            for (int i = 0; i < poseBones.Length; i++)
            {
                var node = poseBones[i];
                if (node == null) continue;
                node.localPosition = Vector3.Lerp(recoveryPositions[i], node.localPosition, t);
                node.localRotation = Quaternion.Slerp(recoveryRotations[i], node.localRotation, t);
            }
            if (protectRecovery)
            {
                // Recovery starts from the corrected pose: do not add its old offset twice.
                visualContactOffset = Vector3.zero;
                ConstrainVisualPose();
            }
            if (t >= 1f)
            {
                recoveringSince = -1f;
                if (protectRecovery) DisableShapeQueries();
                protectRecovery = false;
            }
        }
        internal void ContactEnter(Collision collision) { if (active && walker != null) walker.RagdollCollisionEnter(collision); }
        internal void ContactStay(Collision collision) { if (active && walker != null) walker.RagdollCollisionStay(collision); }
        private void OnDisable() => End(true);
        private void OnDestroy() { if (physicsRoot != null) Destroy(physicsRoot); }
    }
}
