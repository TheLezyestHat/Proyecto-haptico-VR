using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.IO.Ports;
using System.Threading;

public class RobotController : MonoBehaviour
{
    [Header("Configuración Bluetooth")]
    public string portName = "COM3";
    public int baudRate = 115200;

    [Header("Velocidad del Robot")]
    public float velocidadMovimiento = 3f;
    public float velocidadGiro = 100f;

    [Header("Zona muerta IMU (grados)")]
    public float zonaMuertaPitch = 10f;
    public float zonaMuertaRoll = 10f;

    [Header("Ruedas (para animación)")]
    public Transform ruedaFL;
    public Transform ruedaFR;
    public Transform ruedaBL;
    public Transform ruedaBR;
    public float velocidadGiroRueda = 300f;

    // Variables del protocolo
    private float pitch, roll;
    private int botonAdelante, botonAtras, botonDerecha, botonIzquierda;
    private int agarre = 0;
    private int ultimoEstadoAgarre = 0;
    private string modo = "IMU";

    // Componentes y estado del hardware
    private Rigidbody rb;
    private SerialPort serialPort;
    private Thread hiloSerial;
    private string ultimoDatoRecibido = "";
    private bool ejecutando = true;

    // Variables para las Vibraciones Mágicas
    private Coroutine vibracionActual;
    private bool tocandoObjetoManipulable = false; // El robot sabrá si tiene un objeto a la mano

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        IniciarBluetooth();
    }

    public bool GetAgarre() => agarre == 1;

    void IniciarBluetooth()
    {
        try
        {
            serialPort = new SerialPort(portName, baudRate);
            serialPort.ReadTimeout = 50;
            serialPort.Open();
            hiloSerial = new Thread(LeerSerial);
            hiloSerial.IsBackground = true;
            hiloSerial.Start();
            Debug.Log("Bluetooth conectado exitosamente.");
        }
        catch
        {
            Debug.LogWarning("No se pudo conectar al Bluetooth. Modo teclado.");
        }
    }

    void LeerSerial()
    {
        while (ejecutando)
        {
            try
            {
                if (serialPort != null && serialPort.IsOpen)
                {
                    string linea = serialPort.ReadLine();
                    if (!string.IsNullOrEmpty(linea))
                        ultimoDatoRecibido = linea.Trim();
                }
            }
            catch (System.TimeoutException) { }
            catch { }
        }
    }

    void ParsearDatos(string datos)
    {
        string[] partes = datos.Split(',');
        foreach (string parte in partes)
        {
            string[] kv = parte.Split(':');
            if (kv.Length < 2) continue;
            string clave = kv[0].Trim();
            string valor = kv[1].Trim();

            switch (clave)
            {
                case "P": float.TryParse(valor, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pitch); break;
                case "R": float.TryParse(valor, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out roll); break;
                case "A": int.TryParse(valor, out botonAdelante); break;
                case "AT": int.TryParse(valor, out botonAtras); break;
                case "D": int.TryParse(valor, out botonDerecha); break;
                case "IZ": int.TryParse(valor, out botonIzquierda); break;
                case "AG": int.TryParse(valor, out agarre); break;
                case "M": modo = valor; break;
            }
        }
    }

    void FixedUpdate()
    {
        if (!string.IsNullOrEmpty(ultimoDatoRecibido))
        {
            ParsearDatos(ultimoDatoRecibido);
            ultimoDatoRecibido = "";
        }

        float moveInput = 0f;
        float turnInput = 0f;

        if (serialPort != null && serialPort.IsOpen)
        {
            if (modo == "IMU")
            {
                if (Mathf.Abs(roll) > zonaMuertaPitch)
                    moveInput = Mathf.Clamp(roll / 45f, -1f, 1f);

                if (Mathf.Abs(pitch) > zonaMuertaRoll)
                    turnInput = Mathf.Clamp(pitch / 45f, -1f, 1f);
            }
            else
            {
                if (botonAdelante == 1) moveInput = 1f;
                if (botonAtras == 1) moveInput = -1f;
                if (botonDerecha == 1) turnInput = 1f;
                if (botonIzquierda == 1) turnInput = -1f;
            }
        }
        else
        {
            moveInput = Input.GetAxis("Vertical");
            turnInput = Input.GetAxis("Horizontal");
            agarre = Input.GetKey(KeyCode.Space) ? 1 : 0;
        }

        // FÍSICAS
        if (moveInput != 0 || turnInput != 0)
        {
            Vector3 movimiento = transform.forward * moveInput * velocidadMovimiento * Time.fixedDeltaTime;
            rb.MovePosition(rb.position + movimiento);

            float giro = turnInput * velocidadGiro * Time.fixedDeltaTime;
            Quaternion rotacion = Quaternion.Euler(0f, giro, 0f);
            rb.MoveRotation(rb.rotation * rotacion);
        }

        AnimarRuedas(moveInput, turnInput);

        // --- LÓGICA INTELIGENTE DE AGARRE (VERSIÓN RADAR) ---
        if (agarre != ultimoEstadoAgarre)
        {
            // 1. Creamos un "Radar" de 1.5 metros alrededor del centro del robot
            bool hayCajaCerca = false;
            float radioDeAgarre = 1.5f; // Puedes subir este número si tu robot es muy grande

            // Revisa todos los objetos que estén dentro de la esfera invisible
            Collider[] objetosCercanos = Physics.OverlapSphere(transform.position, radioDeAgarre);
            foreach (Collider obj in objetosCercanos)
            {
                if (obj.CompareTag("Manipulable"))
                {
                    hayCajaCerca = true;
                    break; // Encontramos una, dejamos de buscar
                }
            }

            Debug.Log("Botón: " + agarre + " | ¿Hay caja en el radar?: " + hayCajaCerca);

            // 2. Si apretó el botón Y hay una caja en el radar, ¡VIBRA!
            if (agarre == 1 && hayCajaCerca)
            {
                ActivarVibracion("1", 0.3f);
            }
            // 3. Si soltó el botón Y hay una caja cerca, vibra también
            else if (agarre == 0 && hayCajaCerca)
            {
                ActivarVibracion("1", 0.2f);
            }

            ultimoEstadoAgarre = agarre;
        }
    }

    void AnimarRuedas(float avance, float giro)
    {
        float velBase = avance * velocidadGiroRueda * Time.fixedDeltaTime;
        float velIzq = velBase - giro * velocidadGiroRueda * 0.5f * Time.fixedDeltaTime;
        float velDer = velBase + giro * velocidadGiroRueda * 0.5f * Time.fixedDeltaTime;

        if (ruedaFL != null) ruedaFL.Rotate(velIzq, 0f, 0f, Space.Self);
        if (ruedaBL != null) ruedaBL.Rotate(velIzq, 0f, 0f, Space.Self);
        if (ruedaFR != null) ruedaFR.Rotate(velDer, 0f, 0f, Space.Self);
        if (ruedaBR != null) ruedaBR.Rotate(velDer, 0f, 0f, Space.Self);
    }

    // --- NUEVO SISTEMA DE VIBRACIÓN CON TEMPORIZADOR ---

    public void ActivarVibracion(string codigoMotor, float duracionEnSegundos)
    {
        // Si ya estaba vibrando por otra cosa, cancelamos esa orden y lanzamos la nueva
        if (vibracionActual != null) StopCoroutine(vibracionActual);

        vibracionActual = StartCoroutine(RutinaVibrar(codigoMotor, duracionEnSegundos));
    }

    private IEnumerator RutinaVibrar(string codigoMotor, float duracion)
    {
        // Vamos a enviar el código varias veces para obligar al ESP32 a mantener la vibración
        int repeticiones = 5; // Enviará el "1" (o "2") cinco veces seguidas
        float tiempoEntreEnvios = duracion / repeticiones;

        for (int i = 0; i < repeticiones; i++)
        {
            EnviarAlPuerto(codigoMotor); // Dispara el comando al ESP32
            yield return new WaitForSeconds(tiempoEntreEnvios); // Espera una fracción de segundo
        }

        EnviarAlPuerto("0"); // Finalmente le ordenamos que se apague
    }

    void EnviarAlPuerto(string valor)
    {
        try
        {
            if (serialPort != null && serialPort.IsOpen)
            {
                serialPort.WriteLine(valor);
                Debug.Log(">> ENVIANDO AL ESP32: " + valor);
            }
        }
        catch { }
    }

    // --- DETECCIÓN DE COLISIONES DEL PADRE ---

    void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Manipulable"))
        {
            tocandoObjetoManipulable = true; // Avisa que hay un objeto cerca, pero NO vibra aún
        }
        else if (collision.gameObject.CompareTag("Pared"))
        {
            ActivarVibracion("2", 0.5f); // Medio segundo de vibración fuerte para el choque
        }
    }

    void OnCollisionExit(Collision collision)
    {
        if (collision.gameObject.CompareTag("Manipulable"))
        {
            tocandoObjetoManipulable = false; // Ya no tiene el objeto a la mano
        }
    }

    // (Lo mismo pero para Triggers por si tus objetos son invisibles a la física dura)
    void OnTriggerEnter(Collider other)
    {
        if (other.gameObject.CompareTag("Manipulable")) tocandoObjetoManipulable = true;
        else if (other.gameObject.CompareTag("Pared")) ActivarVibracion("2", 0.5f);
    }

    void OnTriggerExit(Collider other)
    {
        if (other.gameObject.CompareTag("Manipulable")) tocandoObjetoManipulable = false;
    }

    void OnApplicationQuit()
    {
        ejecutando = false;
        if (serialPort != null && serialPort.IsOpen)
        {
            EnviarAlPuerto("0");
            serialPort.Close();
        }
    }
}