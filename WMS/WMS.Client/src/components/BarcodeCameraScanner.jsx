
import { useEffect, useRef, useState } from 'react'

const FORMATS = [
    'code_128',
    'code_39',
    'code_93',
    'codabar',
    'ean_13',
    'ean_8',
    'itf',
    'upc_a',
    'upc_e',
    'qr_code'
]

export default function BarcodeCameraScanner({
    onScan,
    disabled = false,
    label = 'Scan with Camera'
}) {
    const videoRef = useRef(null)
    const streamRef = useRef(null)
    const detectorRef = useRef(null)
    const animationRef = useRef(null)
    const scanningRef = useRef(false)
    const lastValueRef = useRef('')

    const [active, setActive] = useState(false)
    const [message, setMessage] = useState('')
    const [starting, setStarting] = useState(false)

    const stopScanner = () => {
        scanningRef.current = false

        if (animationRef.current) {
            cancelAnimationFrame(animationRef.current)
            animationRef.current = null
        }

        if (streamRef.current) {
            streamRef.current.getTracks().forEach(track => track.stop())
            streamRef.current = null
        }

        if (videoRef.current) {
            videoRef.current.srcObject = null
        }

        setActive(false)
        setStarting(false)
    }

    useEffect(() => {
        return () => {
            scanningRef.current = false

            if (animationRef.current) {
                cancelAnimationFrame(animationRef.current)
            }

            if (streamRef.current) {
                streamRef.current.getTracks().forEach(track => track.stop())
            }
        }
    }, [])

    const detectBarcode = async () => {
        if (!scanningRef.current || !videoRef.current) {
            return
        }

        const video = videoRef.current

        if (
            video.readyState >= HTMLMediaElement.HAVE_CURRENT_DATA &&
            video.videoWidth > 0
        ) {
            try {
                const results = await detectorRef.current.detect(video)

                if (results.length > 0) {
                    const value = results[0].rawValue?.trim()

                    if (value && value !== lastValueRef.current) {
                        lastValueRef.current = value
                        stopScanner()
                        onScan(value)
                        return
                    }
                }
            } catch {
                // Continue scanning when a frame cannot be decoded.
            }
        }

        if (scanningRef.current) {
            animationRef.current = requestAnimationFrame(detectBarcode)
        }
    }

    const startScanner = async () => {
        setMessage('')
        lastValueRef.current = ''

        if (!window.isSecureContext) {
            setMessage(
                'Camera access requires HTTPS or localhost.'
            )
            return
        }

        if (!navigator.mediaDevices?.getUserMedia) {
            setMessage(
                'Camera access is not supported by this browser.'
            )
            return
        }

        if (!('BarcodeDetector' in window)) {
            setMessage(
                'This browser does not support native barcode detection. Use a USB/Bluetooth scanner or a supported browser.'
            )
            return
        }

        setStarting(true)

        try {
            const supportedFormats =
                await window.BarcodeDetector.getSupportedFormats()

            const formats = FORMATS.filter(format =>
                supportedFormats.includes(format)
            )

            if (formats.length === 0) {
                throw new Error(
                    'This browser does not support the required barcode formats.'
                )
            }

            detectorRef.current = new window.BarcodeDetector({
                formats
            })

            const stream = await navigator.mediaDevices.getUserMedia({
                audio: false,
                video: {
                    facingMode: { ideal: 'environment' },
                    width: { ideal: 1280 },
                    height: { ideal: 720 }
                }
            })

            streamRef.current = stream

            if (!videoRef.current) {
                throw new Error('Camera preview could not be initialized.')
            }

            videoRef.current.srcObject = stream
            await videoRef.current.play()

            scanningRef.current = true
            setActive(true)
            setStarting(false)

            animationRef.current =
                requestAnimationFrame(detectBarcode)
        } catch (error) {
            stopScanner()

            if (error.name === 'NotAllowedError') {
                setMessage(
                    'Camera permission was denied. Allow camera access in your browser settings.'
                )
            } else if (error.name === 'NotFoundError') {
                setMessage('No camera was found on this device.')
            } else {
                setMessage(
                    error.message || 'Unable to start the camera scanner.'
                )
            }
        }
    }

    return (
        <div className="barcode-camera">
            {!active ? (
                <button
                    type="button"
                    className="barcode-camera-button"
                    onClick={startScanner}
                    disabled={disabled || starting}
                >
                    {starting ? 'Starting Camera...' : `📷 ${label}`}
                </button>
            ) : (
                <button
                    type="button"
                    className="barcode-camera-button barcode-camera-stop"
                    onClick={stopScanner}
                >
                    Stop Camera
                </button>
            )}

            {message && (
                <p className="barcode-camera-message" role="alert">
                    {message}
                </p>
            )}

            {(active || starting) && (
                <div className="barcode-camera-preview">
                    <video
                        ref={videoRef}
                        autoPlay
                        muted
                        playsInline
                    />

                    <div className="barcode-camera-guide">
                        <span />
                    </div>

                    <p>
                        Position the barcode inside the scanning area.
                    </p>
                </div>
            )}
        </div>
    )
}
