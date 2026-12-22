package ng.landadmin.land_admin

import android.annotation.SuppressLint
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothSocket
import android.content.Context
import android.os.Handler
import android.os.Looper
import io.flutter.plugin.common.BinaryMessenger
import io.flutter.plugin.common.EventChannel
import io.flutter.plugin.common.MethodCall
import io.flutter.plugin.common.MethodChannel
import java.io.IOException
import java.util.UUID
import java.util.concurrent.Executors

/**
 * Classic Bluetooth serial (SPP) to a paired survey receiver, for lib/survey/links/bluetooth_links.dart.
 * The Dart side asks for the Bluetooth permission before it calls anything here.
 */
@SuppressLint("MissingPermission")
class BluetoothSerial(private val context: Context, messenger: BinaryMessenger) :
    MethodChannel.MethodCallHandler, EventChannel.StreamHandler {

    private val methods = MethodChannel(messenger, "land_admin/bluetooth_serial").also { it.setMethodCallHandler(this) }
    private val events = EventChannel(messenger, "land_admin/bluetooth_serial/data").also { it.setStreamHandler(this) }
    private val main = Handler(Looper.getMainLooper())
    private val connector = Executors.newSingleThreadExecutor()
    private val writer = Executors.newSingleThreadExecutor()

    @Volatile private var socket: BluetoothSocket? = null

    private val adapter get() = context.getSystemService(BluetoothManager::class.java)?.adapter

    override fun onMethodCall(call: MethodCall, result: MethodChannel.Result) {
        try {
            when (call.method) {
                "pairedDevices" -> result.success(
                    adapter?.bondedDevices.orEmpty().map { mapOf("address" to it.address, "name" to (it.name ?: it.address)) }
                )
                "connect" -> connect(call.arguments as String, result)
                "write" -> write(call.arguments as ByteArray, result)
                "disconnect" -> {
                    close()
                    result.success(null)
                }
                else -> result.notImplemented()
            }
        } catch (e: SecurityException) {
            result.error("permission", "Allow Bluetooth for this app in the phone's settings.", null)
        }
    }

    private fun connect(address: String, result: MethodChannel.Result) {
        val device = adapter?.getRemoteDevice(address)
            ?: return result.error("unavailable", "This phone has no Bluetooth.", null)
        close()
        connector.execute {
            var opened: BluetoothSocket? = null
            try {
                adapter?.cancelDiscovery()
                opened = device.createRfcommSocketToServiceRecord(SERIAL_PORT)
                opened.connect()
                socket = opened
                main.post { result.success(null) }
            } catch (e: Exception) {
                try { opened?.close() } catch (_: IOException) {}
                main.post { result.error("connect", "Could not connect. Check that the receiver is on, close by and not used by another phone.", null) }
            }
        }
    }

    private fun write(data: ByteArray, result: MethodChannel.Result) {
        val open = socket ?: return result.error("closed", "The receiver is not connected.", null)
        writer.execute {
            try {
                open.outputStream.write(data)
                main.post { result.success(null) }
            } catch (e: IOException) {
                main.post { result.error("write", "The receiver stopped answering.", null) }
            }
        }
    }

    override fun onListen(arguments: Any?, sink: EventChannel.EventSink) {
        val open = socket ?: return sink.endOfStream()
        Thread({
            val buffer = ByteArray(4096)
            try {
                while (true) {
                    val n = open.inputStream.read(buffer)
                    if (n < 0) break
                    val chunk = buffer.copyOf(n)
                    main.post { if (socket === open) sink.success(chunk) }
                }
            } catch (_: IOException) {
                // Closed by us, switched off or out of range.
            }
            main.post {
                if (socket === open) {
                    close()
                    sink.endOfStream()
                }
            }
        }, "receiver-reader").start()
    }

    override fun onCancel(arguments: Any?) = close()

    private fun close() {
        val open = socket
        socket = null
        try { open?.close() } catch (_: IOException) {}
    }

    fun dispose() {
        methods.setMethodCallHandler(null)
        events.setStreamHandler(null)
        close()
        connector.shutdown()
        writer.shutdown()
    }

    private companion object {
        val SERIAL_PORT: UUID = UUID.fromString("00001101-0000-1000-8000-00805F9B34FB")
    }
}
