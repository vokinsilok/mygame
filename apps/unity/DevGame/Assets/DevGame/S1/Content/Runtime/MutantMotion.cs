using System.Collections.Generic;
using UnityEngine;

namespace DevGame.S1.Content
{
    /// <summary>Проекция подтверждённого состояния только на визуал. Не управляет root, физикой или уроном.</summary>
    [DisallowMultipleComponent]
    public sealed class MutantMotion : MonoBehaviour
    {
        sealed class Surface
        {
            public Mesh Mesh;
            public Vector3[] Rest;
            public Vector3[] Working;
        }
        readonly List<Surface> surfaces = new List<Surface>();
        Transform[] pieces;
        Vector3[] restPositions;
        Quaternion[] restRotations;
        Vector3 targetPosition;
        Quaternion heading;
        float lastHealth;
        float maxHealthSeen;
        float hurt;
        float strike;
        float death;
        float gait;
        float speed;
        bool initialized;
        bool wasAttacking;
        bool dead;

        void Awake()
        {
            heading = transform.rotation;
            pieces = new Transform[transform.childCount];
            restPositions = new Vector3[pieces.Length];
            restRotations = new Quaternion[pieces.Length];
            for (int i = 0; i < pieces.Length; i++)
            {
                pieces[i] = transform.GetChild(i);
                restPositions[i] = pieces[i].localPosition;
                restRotations[i] = pieces[i].localRotation;
            }
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
                var copy = Instantiate(filter.sharedMesh);
                copy.name = filter.sharedMesh.name + " [S1 motion instance]";
                copy.MarkDynamic(); filter.sharedMesh = copy;
                var vertices = copy.vertices;
                surfaces.Add(new Surface {Mesh = copy, Rest = vertices, Working = new Vector3[vertices.Length]});
            }
        }

        /// <param name="position">Подтверждённая мировая позиция визуала.</param>
        /// <param name="health">Положительное здоровье в единицах сервера; 0 или меньше — смерть.</param>
        /// <param name="attack">Подтверждённый флаг атаки. Новая атака по переходу false → true.</param>
        public void SetProjection(Vector3 position, float health, bool attack)
        {
            if (!Finite(position.x) || !Finite(position.y) || !Finite(position.z) || !Finite(health)) return;
            if (!initialized)
            {
                targetPosition = position; transform.position = position;
                lastHealth = health; initialized = true;
            }
            Vector3 travel = position - targetPosition; travel.y = 0;
            if (travel.sqrMagnitude > .0004f) heading = Quaternion.LookRotation(travel.normalized, Vector3.up);
            if (health > 0 && health < lastHealth) hurt = 1;
            if (health > 0 && attack && !wasAttacking) strike = 1;
            if (health > 0 && dead) { death = 0; hurt = 0; strike = 0; }
            maxHealthSeen = Mathf.Max(maxHealthSeen, health);
            dead = health <= 0; wasAttacking = attack; lastHealth = health;
            targetPosition = position;
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        void LateUpdate()
        {
            if (!initialized) return;
            float dt = Mathf.Min(Time.deltaTime, .1f);
            Vector3 before = transform.position;
            transform.position = Vector3.Lerp(before, targetPosition, 1 - Mathf.Exp(-14 * dt));
            transform.rotation = Quaternion.Slerp(transform.rotation, heading, 1 - Mathf.Exp(-9 * dt));
            float measured = dt > .0001f ? Vector3.Distance(before, transform.position) / dt : 0;
            speed = Mathf.Lerp(speed, Mathf.Min(measured, 6), 1 - Mathf.Exp(-8 * dt));
            gait += dt * (2 + speed * 3.7f);
            hurt = Mathf.MoveTowards(hurt, 0, dt * 3.8f);
            strike = Mathf.MoveTowards(strike, 0, dt * 2.7f);
            death = Mathf.MoveTowards(death, dead ? 1 : 0, dt * 1.6f);
            float alive = 1 - death;
            float walking = Mathf.Clamp01(speed / 1.5f) * alive;
            float limp = lastHealth > 0 && (hurt > 0 || lastHealth < maxHealthSeen * .4f) ? .55f : 1;
            float attackPulse = Mathf.Sin(strike * Mathf.PI);
            float breath = Mathf.Sin(Time.time * 3.4f) * .012f * alive;
            for (int i = 0; i < pieces.Length; i++)
            {
                pieces[i].localPosition = restPositions[i] + new Vector3(
                    Mathf.Sin(gait * .5f) * .025f * walking,
                    Mathf.Abs(Mathf.Sin(gait)) * .035f * walking - death * .32f,
                    attackPulse * .28f * alive - hurt * .07f);
                pieces[i].localRotation = restRotations[i] * Quaternion.Euler(
                    -attackPulse * 12 * alive + hurt * 5,
                    0, death * 78 + Mathf.Sin(gait) * 2 * walking);
            }
            foreach (var surface in surfaces)
            {
                for (int i = 0; i < surface.Rest.Length; i++)
                {
                    Vector3 p = surface.Rest[i];
                    // Grounded hooves swing in opposing diagonal pairs; no authoritative contact calculation.
                    float leg = (1 - Mathf.SmoothStep(.15f, .55f, p.y)) * Mathf.SmoothStep(.055f, .14f, Mathf.Abs(p.x));
                    float phase = gait + (p.x * p.z > 0 ? 0 : Mathf.PI);
                    float sideLimp = p.x < 0 ? limp : 1;
                    p.z += Mathf.Sin(phase) * .16f * leg * walking * sideLimp;
                    p.y += Mathf.Max(0, Mathf.Cos(phase)) * .10f * leg * walking * sideLimp;
                    float torso = Mathf.SmoothStep(.35f, .8f, p.y);
                    p.x *= 1 + breath * torso;
                    p.y += breath * torso;
                    float head = Mathf.SmoothStep(.55f, 1.1f, p.z);
                    p.y -= head * attackPulse * .12f * alive;
                    surface.Working[i] = p;
                }
                surface.Mesh.vertices = surface.Working;
                surface.Mesh.RecalculateBounds();
            }
        }

        void OnDestroy()
        {
            foreach (var surface in surfaces) if (surface.Mesh != null) Destroy(surface.Mesh);
        }
    }
}
