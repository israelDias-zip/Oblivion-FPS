using UnityEngine;

/// <summary>
/// Oblivion - CameraEffects
/// Substitui o antigo CameraFollow.cs (que era da câmera top-down 2D).
/// Fica na câmera (filha do Player). Cuida de:
///  - Head bob: balanço leve ao caminhar/correr.
///  - Shake: usado pelo SanityHUD quando a sanidade está crítica.
///  - Anti-clipping: impede a câmera de entrar nas paredes. Um SphereCast sai
///    do centro do corpo do jogador até a posição desejada da câmera; se bater
///    em algo, a câmera para antes da parede.
/// Tudo mexe só em localPosition, então não conflita com o MouseLook
/// (que mexe só em localRotation).
///
/// SETUP:
/// 1. Anexe este script na Main Camera (filha do Player).
/// 2. Arraste o CharacterController do Player em "Player Controller"
///    (opcional — sem isso o head bob simplesmente fica desativado).
/// </summary>
[RequireComponent(typeof(Camera))]
public class CameraEffects : MonoBehaviour
{
    [Header("Referências")]
    [SerializeField] private CharacterController playerController;

    [Header("Head Bob")]
    [SerializeField] private bool enableHeadBob = true;
    [SerializeField] private float bobFrequency = 1.8f;
    [SerializeField] private float bobAmount = 0.035f;
    [SerializeField] private float sprintBobMultiplier = 1.4f;

    [Header("Colisão (não deixa a câmera entrar nas paredes)")]
    [SerializeField] private bool preventClipping = true;
    [Tooltip("Raio da esfera de teste. Precisa ser maior que o Near Clip da câmera.")]
    [SerializeField] private float clipRadius = 0.2f;
    [SerializeField] private LayerMask clipMask = ~0;

    /// <summary>Deslocamento de shake, controlado externamente (ex.: SanityHUD).</summary>
    public Vector3 ShakeOffset { get; set; } = Vector3.zero;

    private float kickAmount, kickTime, kickDuration;

    /// <summary>Tranco curto na câmera (sustos). Soma por cima do ShakeOffset do SanityHUD.</summary>
    public void Kick(float amount, float duration)
    {
        kickAmount = Mathf.Max(kickAmount * (1f - KickProgress()), amount);
        kickDuration = Mathf.Max(0.05f, duration);
        kickTime = 0f;
    }

    float KickProgress() => kickDuration > 0f ? Mathf.Clamp01(kickTime / kickDuration) : 1f;

    private Vector3 restLocalPos;
    private float bobTimer;

    void Awake()
    {
        // Câmera em primeira pessoa precisa ser em perspectiva e com near clip
        // menor que o raio do jogador; senão o plano de corte entra nas paredes.
        Camera cam = GetComponent<Camera>();
        cam.orthographic = false;
        cam.nearClipPlane = Mathf.Min(cam.nearClipPlane, 0.05f);
        clipRadius = Mathf.Max(clipRadius, cam.nearClipPlane * 3f);
    }

    void Start()
    {
        restLocalPos = transform.localPosition;

        if (playerController == null)
            playerController = GetComponentInParent<CharacterController>();
    }

    void LateUpdate()
    {
        Vector3 bobOffset = Vector3.zero;

        if (enableHeadBob && playerController != null)
        {
            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            bool moving = (Mathf.Abs(h) > 0.1f || Mathf.Abs(v) > 0.1f) && playerController.isGrounded;
            bool sprinting = Input.GetKey(KeyCode.LeftShift);

            if (moving)
            {
                float freq = bobFrequency * (sprinting ? sprintBobMultiplier : 1f);
                bobTimer += Time.deltaTime * freq * 2f * Mathf.PI;
                bobOffset = new Vector3(0f, Mathf.Sin(bobTimer) * bobAmount, 0f);
            }
            else
            {
                bobTimer = 0f;
            }
        }

        Vector3 kick = Vector3.zero;
        if (kickAmount > 0f)
        {
            kickTime += Time.deltaTime;
            float k = 1f - KickProgress();
            kick = (Vector3)Random.insideUnitCircle * kickAmount * k * k;
            if (k <= 0f) kickAmount = 0f;
        }

        Vector3 desired = restLocalPos + bobOffset + ShakeOffset + kick;
        if (preventClipping && transform.parent != null)
            desired = ResolveClipping(desired);

        transform.localPosition = desired;
    }

    /// <summary>
    /// Lança uma esfera do eixo do corpo (onde o CharacterController garante
    /// espaço livre) até a posição desejada. Se algo estiver no caminho,
    /// devolve a posição segura logo antes do obstáculo.
    /// </summary>
    Vector3 ResolveClipping(Vector3 desiredLocal)
    {
        Transform body = transform.parent;
        Vector3 pivot = body.TransformPoint(new Vector3(0f, desiredLocal.y, 0f));
        Vector3 target = body.TransformPoint(desiredLocal);

        Vector3 dir = target - pivot;
        float dist = dir.magnitude;
        if (dist < 0.0001f) return desiredLocal;
        dir /= dist;

        RaycastHit hit;
        if (Physics.SphereCast(pivot, clipRadius, dir, out hit, dist, clipMask, QueryTriggerInteraction.Ignore))
            return body.InverseTransformPoint(pivot + dir * Mathf.Max(0f, hit.distance));

        return desiredLocal;
    }
}
