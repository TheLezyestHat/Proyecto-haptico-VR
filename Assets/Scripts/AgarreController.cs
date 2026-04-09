using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AgarreController : MonoBehaviour
{
    [Header("Configuración de Agarre")]
    [Tooltip("Transform desde donde el robot 'agarra' (ponlo al frente del robot)")]
    public Transform puntoAgarre;

    [Tooltip("Distancia máxima para detectar objeto agarrable")]
    public float distanciaAgarre = 1.5f;

    [Tooltip("Layer de objetos manipulables (opcional)")]
    public LayerMask layerManipulable;

    // Referencia al objeto actualmente agarrado
    private GameObject objetoAgarrado = null;
    private bool agarreAnterior = false;

    // Referencia al RobotController para leer el boton AG
    private RobotController robotController;

    void Start()
    {
        robotController = GetComponent<RobotController>();

        if (puntoAgarre == null)
        {
            // Si no asignaste punto de agarre, usa el frente del robot
            puntoAgarre = this.transform;
            Debug.LogWarning("PuntoAgarre no asignado. Usando transform del robot.");
        }
    }

    void Update()
    {
        // Leer el boton de agarre desde RobotController
        bool botonAgarre = robotController.GetAgarre();

        // Detectar flanco: solo actua cuando se PRESIONA (no mientras se mantiene)
        if (botonAgarre && !agarreAnterior)
        {
            if (objetoAgarrado == null)
                IntentarAgarrar();
            else
                Soltar();
        }

        agarreAnterior = botonAgarre;
    }

    void IntentarAgarrar()
    {
        // Busca objetos con tag "Manipulable" dentro del radio de agarre
        Collider[] objetosCercanos = Physics.OverlapSphere(
            puntoAgarre.position,
            distanciaAgarre,
            layerManipulable == 0 ? ~0 : layerManipulable
        );

        float menorDistancia = Mathf.Infinity;
        GameObject objetoMasCercano = null;

        foreach (Collider col in objetosCercanos)
        {
            if (col.CompareTag("Manipulable"))
            {
                float dist = Vector3.Distance(puntoAgarre.position, col.transform.position);
                if (dist < menorDistancia)
                {
                    menorDistancia = dist;
                    objetoMasCercano = col.gameObject;
                }
            }
        }

        if (objetoMasCercano != null)
        {
            objetoAgarrado = objetoMasCercano;

            // Desactiva fisica del objeto para que no actúen fuerzas externas
            Rigidbody rbObjeto = objetoAgarrado.GetComponent<Rigidbody>();
            if (rbObjeto != null)
            {
                rbObjeto.isKinematic = true;
            }

            // Desactiva su collider para que no interfiera con el movimiento del robot
            Collider colObjeto = objetoAgarrado.GetComponent<Collider>();
            if (colObjeto != null)
            {
                colObjeto.enabled = false;
            }

            // --- OPTIMIZACIÓN REALIZADA ---
            // Hacemos al objeto hijo del PuntoAgarre para que lo siga automaticamente
            objetoAgarrado.transform.SetParent(puntoAgarre);
            // Opcional: Centrarlo en el punto de agarre si lo deseas
            objetoAgarrado.transform.localPosition = Vector3.forward * 0.5f;
            // ------------------------------

            Debug.Log("Objeto agarrado: " + objetoAgarrado.name);
        }
        else
        {
            Debug.Log("No hay objeto Manipulable cerca para agarrar.");
        }
    }

    void Soltar()
    {
        if (objetoAgarrado != null)
        {
            // --- OPTIMIZACIÓN REALIZADA ---
            // Le quitamos el padre para que sea libre en la escena de nuevo
            objetoAgarrado.transform.SetParent(null);
            // ------------------------------

            // Reactiva fisica
            Rigidbody rbObjeto = objetoAgarrado.GetComponent<Rigidbody>();
            if (rbObjeto != null)
            {
                rbObjeto.isKinematic = false;
            }

            // Reactiva collider
            Collider colObjeto = objetoAgarrado.GetComponent<Collider>();
            if (colObjeto != null)
            {
                colObjeto.enabled = true;
            }

            Debug.Log("Objeto soltado: " + objetoAgarrado.name);
            objetoAgarrado = null;
        }
    }

    // Visualiza el radio de agarre en el editor
    void OnDrawGizmosSelected()
    {
        if (puntoAgarre != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(puntoAgarre.position, distanciaAgarre);
        }
    }
}