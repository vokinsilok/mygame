using UnityEngine;

namespace DevGame.S1.Content
{
    /// <summary>Локальный визуал/звук подтверждённого выстрела; не создаёт projectile и не меняет урон.</summary>
    [DisallowMultipleComponent]
    public sealed class GunFeedback : MonoBehaviour
    {
        public AudioClip ShotClip;
        public Transform Muzzle;
        AudioSource audioSource;
        Light flash;
        ParticleSystem sparks;
        Material sparkMaterial;
        Transform[] pieces;
        Vector3[] positions;
        Quaternion[] rotations;
        float recoil;
        float flashTime;
        bool ready;

        void Awake() => EnsureReady();

        void EnsureReady()
        {
            if (ready) return;
            ready = true;
            pieces = new Transform[transform.childCount];
            positions = new Vector3[pieces.Length]; rotations = new Quaternion[pieces.Length];
            for (int i = 0; i < pieces.Length; i++)
            {
                pieces[i] = transform.GetChild(i);
                positions[i] = pieces[i].localPosition; rotations[i] = pieces[i].localRotation;
            }
            if (Muzzle == null)
            {
                Muzzle = new GameObject("Muzzle").transform;
                Muzzle.SetParent(transform, false); Muzzle.localPosition = new Vector3(0, .045f, .88f);
            }
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false; audioSource.spatialBlend = 1;
            audioSource.minDistance = 2; audioSource.maxDistance = 65; audioSource.volume = .7f;
            flash = new GameObject("Подтверждённый дульный свет").AddComponent<Light>();
            flash.transform.SetParent(Muzzle, false); flash.type = LightType.Point;
            flash.color = new Color(1, .68f, .25f); flash.range = 4;
            flash.intensity = 0; flash.shadows = LightShadows.None;
            sparks = new GameObject("Дульная вспышка").AddComponent<ParticleSystem>();
            sparks.transform.SetParent(Muzzle, false);
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main; main.playOnAwake = false; main.loop = false;
            main.startLifetime = .045f; main.startSpeed = 2.5f; main.startSize = .065f;
            main.startColor = new Color(1, .72f, .28f); main.maxParticles = 32;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = sparks.emission; emission.enabled = false;
            var shape = sparks.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 16; shape.radius = .008f;
            var shader = Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
            if (shader != null)
            {
                sparkMaterial = new Material(shader) {name = "S1 generated muzzle spark"};
                sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparkMaterial;
            }
        }

        /// <summary>Вызывает gameplay только после подтверждения выстрела сервером.</summary>
        public void PlayShot()
        {
            EnsureReady();
            if (ShotClip != null) audioSource.PlayOneShot(ShotClip);
            recoil = Mathf.Min(1.4f, recoil + 1);
            flashTime = .055f; flash.intensity = 3.5f;
            sparks.Emit(8);
        }

        void LateUpdate()
        {
            if (!ready) return;
            recoil = Mathf.MoveTowards(recoil, 0, Time.deltaTime * 8);
            flashTime = Mathf.Max(0, flashTime - Time.deltaTime);
            flash.intensity = flashTime > 0 ? flashTime / .055f * 3.5f : 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] == null || pieces[i] == Muzzle) continue;
                pieces[i].localPosition = positions[i] + Vector3.back * (.055f * recoil);
                pieces[i].localRotation = rotations[i] * Quaternion.Euler(-5 * recoil, 0, 0);
            }
        }

        void OnDisable()
        {
            recoil = 0; flashTime = 0;
            if (flash != null) flash.intensity = 0;
            if (sparks != null) sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (pieces == null) return;
            for (int i = 0; i < pieces.Length; i++)
                if (pieces[i] != null && pieces[i] != Muzzle)
                { pieces[i].localPosition = positions[i]; pieces[i].localRotation = rotations[i]; }
        }

        void OnDestroy() { if (sparkMaterial != null) Destroy(sparkMaterial); }
    }
}
