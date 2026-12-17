
import { useEffect, useMemo, useState } from "react";
import api from "../../../services/api";
import "./qualityinspection.css";

const initialCreateForm = {
    lotId: "",
    inspectionType: "RECEIVING",
    receiptId: "",
    productionOrderId: "",
    remarks: ""
};

const initialLineForm = {
    parameterId: "",
    measuredValue: "",
    minimumValue: "",
    maximumValue: "",
    remarks: ""
};

const initialFinalizeForm = {
    lotQualityStatus: "APPROVED",
    reason: "",
    remarks: ""
};

const getErrorMessage = (error, fallback) =>
    error?.response?.data?.message ||
    error?.response?.data?.title ||
    error?.message ||
    fallback;

const formatDate = (date) => {
    if (!date) return "-";

    const parsedDate = new Date(date);

    return Number.isNaN(parsedDate.getTime())
        ? "-"
        : parsedDate.toLocaleString();
};

const statusClass = (status) => {
    switch (String(status || "").toUpperCase()) {
        case "PASSED":
        case "PASS":
        case "APPROVED":
            return "status-approved";

        case "FAILED":
        case "FAIL":
        case "REJECTED":
            return "status-rejected";

        case "PENDING":
            return "status-pending";

        case "QUARANTINED":
            return "status-quarantined";

        default:
            return "";
    }
};

export default function QualityInspections() {
    const [inspections, setInspections] = useState([]);
    const [lots, setLots] = useState([]);
    const [receipts, setReceipts] = useState([]);
    const [parameters, setParameters] = useState([]);

    const [selectedInspection, setSelectedInspection] = useState(null);

    const [showCreateForm, setShowCreateForm] = useState(false);
    const [loading, setLoading] = useState(false);
    const [saving, setSaving] = useState(false);
    const [addingLine, setAddingLine] = useState(false);
    const [finalizing, setFinalizing] = useState(false);

    const [error, setError] = useState("");
    const [success, setSuccess] = useState("");

    const [search, setSearch] = useState("");
    const [statusFilter, setStatusFilter] = useState("ALL");

    const [createForm, setCreateForm] = useState(initialCreateForm);
    const [lineForm, setLineForm] = useState(initialLineForm);
    const [finalizeForm, setFinalizeForm] = useState(initialFinalizeForm);

    useEffect(() => {
        loadInitialData();
    }, []);

    const postedReceipts = useMemo(
        () =>
            receipts.filter(
                (receipt) =>
                    String(receipt.status || "").toUpperCase() === "POSTED"
            ),
        [receipts]
    );

    const selectedReceipt = useMemo(
        () =>
            postedReceipts.find(
                (receipt) =>
                    String(receipt.receiptId) ===
                    String(createForm.receiptId)
            ) || null,
        [postedReceipts, createForm.receiptId]
    );

    const receiptLots = useMemo(() => {
        if (!selectedReceipt?.lines) return [];

        const uniqueLots = new Map();

        selectedReceipt.lines.forEach((line) => {
            if (!line.lotId) return;

            if (!uniqueLots.has(String(line.lotId))) {
                uniqueLots.set(String(line.lotId), {
                    lotId: line.lotId,
                    batchCode: line.batchCode,
                    itemCode: line.itemCode,
                    itemName: line.itemName,
                    qualityStatus: line.inspectionStatus
                });
            }
        });

        return Array.from(uniqueLots.values());
    }, [selectedReceipt]);

    const selectedParameter = useMemo(
        () =>
            parameters.find(
                (parameter) =>
                    String(parameter.parameterId) ===
                    String(lineForm.parameterId)
            ) || null,
        [parameters, lineForm.parameterId]
    );

    const filteredInspections = useMemo(() => {
        const normalizedSearch = search.trim().toLowerCase();

        return inspections.filter((inspection) => {
            const matchesSearch =
                !normalizedSearch ||
                [
                    inspection.inspectionId,
                    inspection.itemCode,
                    inspection.itemName,
                    inspection.lotBatchCode,
                    inspection.inspectionType
                ].some((value) =>
                    String(value || "")
                        .toLowerCase()
                        .includes(normalizedSearch)
                );

            const matchesStatus =
                statusFilter === "ALL" ||
                String(inspection.overallResult || "").toUpperCase() ===
                    statusFilter;

            return matchesSearch && matchesStatus;
        });
    }, [inspections, search, statusFilter]);

    const pendingCount = inspections.filter(
        (inspection) => inspection.overallResult === "PENDING"
    ).length;

    const approvedCount = inspections.filter(
        (inspection) => inspection.overallResult === "APPROVED"
    ).length;

    const rejectedCount = inspections.filter(
        (inspection) => inspection.overallResult === "REJECTED"
    ).length;

    const loadInitialData = async () => {
        try {
            setLoading(true);
            setError("");

            const [
                inspectionResponse,
                lotResponse,
                parameterResponse,
                receiptResponse
            ] = await Promise.all([
                api.get("/quality-inspections"),
                api.get("/inventory-lots"),
                api.get("/quality-parameters"),
                api.get("/goods-receipts")
            ]);

            setInspections(
                Array.isArray(inspectionResponse.data)
                    ? inspectionResponse.data
                    : []
            );

            setLots(
                Array.isArray(lotResponse.data)
                    ? lotResponse.data
                    : []
            );

            setParameters(
                Array.isArray(parameterResponse.data)
                    ? parameterResponse.data
                    : []
            );

            setReceipts(
                Array.isArray(receiptResponse.data)
                    ? receiptResponse.data
                    : []
            );
        } catch (err) {
            setError(
                getErrorMessage(
                    err,
                    "Unable to load quality inspection data."
                )
            );
        } finally {
            setLoading(false);
        }
    };

    const loadInspectionDetails = async (id) => {
        try {
            setError("");
            setSuccess("");

            const response = await api.get(
                `/quality-inspections/${id}`
            );

            setSelectedInspection(response.data);
            setLineForm(initialLineForm);
            setFinalizeForm(initialFinalizeForm);
        } catch (err) {
            setError(
                getErrorMessage(
                    err,
                    "Unable to load inspection details."
                )
            );
        }
    };

    const openCreateForm = () => {
        setCreateForm(initialCreateForm);
        setError("");
        setSuccess("");
        setShowCreateForm(true);
    };

    const closeCreateForm = () => {
        if (saving) return;

        setShowCreateForm(false);
        setCreateForm(initialCreateForm);
    };

    const handleInspectionTypeChange = (inspectionType) => {
        setCreateForm({
            ...initialCreateForm,
            inspectionType
        });
    };

    const handleReceiptChange = (receiptId) => {
        setCreateForm((current) => ({
            ...current,
            receiptId,
            lotId: ""
        }));
    };

    const handleCreateInspection = async (event) => {
        event.preventDefault();

        if (!createForm.lotId) {
            setError("Please select an inventory lot.");
            return;
        }

        if (
            createForm.inspectionType === "RECEIVING" &&
            !createForm.receiptId
        ) {
            setError("Please select a posted goods receipt.");
            return;
        }

        if (
            ["IN_PROCESS", "FINAL"].includes(
                createForm.inspectionType
            ) &&
            !createForm.productionOrderId
        ) {
            setError("Please enter a production order ID.");
            return;
        }

        try {
            setSaving(true);
            setError("");
            setSuccess("");

            const payload = {
                lotId: Number(createForm.lotId),
                inspectionType: createForm.inspectionType,
                receiptId:
                    createForm.inspectionType === "RECEIVING"
                        ? Number(createForm.receiptId)
                        : null,
                productionOrderId:
                    createForm.inspectionType !== "RECEIVING" &&
                    createForm.productionOrderId
                        ? Number(createForm.productionOrderId)
                        : null,
                remarks: createForm.remarks.trim() || null
            };

            const response = await api.post(
                "/quality-inspections",
                payload
            );

            setShowCreateForm(false);
            setCreateForm(initialCreateForm);
            setSuccess("Quality inspection created successfully.");

            await loadInitialData();

            const inspectionId =
                response.data?.inspectionId ??
                response.data?.InspectionId;

            if (inspectionId) {
                await loadInspectionDetails(inspectionId);
            }
        } catch (err) {
            setError(
                getErrorMessage(
                    err,
                    "Unable to create quality inspection."
                )
            );
        } finally {
            setSaving(false);
        }
    };

    const handleAddLine = async (event) => {
        event.preventDefault();

        if (!selectedInspection) return;

        if (!lineForm.parameterId) {
            setError("Please select a quality parameter.");
            return;
        }

        try {
            setAddingLine(true);
            setError("");
            setSuccess("");

            const payload = {
                parameterId: Number(lineForm.parameterId),

                measuredValue:
                    lineForm.measuredValue === ""
                        ? null
                        : Number(lineForm.measuredValue),

                minimumValue:
                    lineForm.minimumValue === ""
                        ? null
                        : Number(lineForm.minimumValue),

                maximumValue:
                    lineForm.maximumValue === ""
                        ? null
                        : Number(lineForm.maximumValue),

                remarks: lineForm.remarks.trim() || null
            };

            await api.post(
                `/quality-inspections/${selectedInspection.inspectionId}/lines`,
                payload
            );

            setSuccess(
                "Inspection measurement added successfully."
            );

            setLineForm(initialLineForm);

            await loadInspectionDetails(
                selectedInspection.inspectionId
            );

            await loadInitialData();
        } catch (err) {
            setError(
                getErrorMessage(
                    err,
                    "Unable to add inspection measurement."
                )
            );
        } finally {
            setAddingLine(false);
        }
    };

    const handleFinalize = async (event) => {
        event.preventDefault();

        if (!selectedInspection) return;

        const confirmed = window.confirm(
            "Are you sure you want to finalize this inspection? This action cannot be undone."
        );

        if (!confirmed) return;

        try {
            setFinalizing(true);
            setError("");
            setSuccess("");

            const payload = {
                lotQualityStatus: finalizeForm.lotQualityStatus,
                reason: finalizeForm.reason.trim() || null,
                remarks: finalizeForm.remarks.trim() || null
            };

            await api.post(
                `/quality-inspections/${selectedInspection.inspectionId}/finalize`,
                payload
            );

            setSuccess(
                "Quality inspection finalized successfully."
            );

            await loadInspectionDetails(
                selectedInspection.inspectionId
            );

            await loadInitialData();
        } catch (err) {
            setError(
                getErrorMessage(
                    err,
                    "Unable to finalize quality inspection."
                )
            );
        } finally {
            setFinalizing(false);
        }
    };

    return (
        <div className="quality-page">
            <div className="quality-header">
                <div>
                    <h1>Quality Inspections</h1>
                    <p>
                        Inspect inventory lots and manage quality decisions.
                    </p>
                </div>

                <button
                    type="button"
                    className="quality-primary-btn"
                    onClick={openCreateForm}
                >
                    + New Inspection
                </button>
            </div>

            {error && (
                <div className="quality-alert error">
                    {error}
                </div>
            )}

            {success && (
                <div className="quality-alert success">
                    {success}
                </div>
            )}

            <div className="quality-summary-grid">
                <div className="quality-summary-card">
                    <span>Total Inspections</span>
                    <strong>{inspections.length}</strong>
                </div>

                <div className="quality-summary-card">
                    <span>Pending</span>
                    <strong>{pendingCount}</strong>
                </div>

                <div className="quality-summary-card">
                    <span>Approved</span>
                    <strong>{approvedCount}</strong>
                </div>

                <div className="quality-summary-card">
                    <span>Rejected</span>
                    <strong>{rejectedCount}</strong>
                </div>
            </div>

            {showCreateForm && (
                <div
                    className="quality-modal-backdrop"
                    onClick={closeCreateForm}
                >
                    <div
                        className="quality-modal"
                        onClick={(event) => event.stopPropagation()}
                    >
                        <div className="quality-modal-header">
                            <div>
                                <h2>Create Quality Inspection</h2>
                                <p>
                                    Select the source and inventory lot to inspect.
                                </p>
                            </div>

                            <button
                                type="button"
                                className="quality-modal-close"
                                onClick={closeCreateForm}
                                disabled={saving}
                            >
                                &times;
                            </button>
                        </div>

                        <form onSubmit={handleCreateInspection}>
                            <div className="quality-modal-body">
                                <div className="quality-form-grid">
                                    <div className="quality-field">
                                        <label>Inspection Type *</label>

                                        <select
                                            value={createForm.inspectionType}
                                            onChange={(event) =>
                                                handleInspectionTypeChange(
                                                    event.target.value
                                                )
                                            }
                                            required
                                        >
                                            <option value="RECEIVING">
                                                Receiving
                                            </option>
                                            <option value="IN_PROCESS">
                                                In Process
                                            </option>
                                            <option value="FINAL">
                                                Final
                                            </option>
                                        </select>
                                    </div>

                                    {createForm.inspectionType === "RECEIVING" && (
                                        <>
                                            <div className="quality-field">
                                                <label>
                                                    Posted Goods Receipt *
                                                </label>

                                                <select
                                                    value={createForm.receiptId}
                                                    onChange={(event) =>
                                                        handleReceiptChange(
                                                            event.target.value
                                                        )
                                                    }
                                                    required
                                                >
                                                    <option value="">
                                                        Select posted receipt
                                                    </option>

                                                    {postedReceipts.map((receipt) => (
                                                        <option
                                                            key={receipt.receiptId}
                                                            value={receipt.receiptId}
                                                        >
                                                            {receipt.receiptNumber}
                                                            {" | "}
                                                            {receipt.warehouseName}
                                                            {" | "}
                                                            {formatDate(
                                                                receipt.receiptDate
                                                            )}
                                                        </option>
                                                    ))}
                                                </select>

                                                {postedReceipts.length === 0 && (
                                                    <small>
                                                        No posted goods receipts are available.
                                                    </small>
                                                )}
                                            </div>

                                            <div className="quality-field full-width">
                                                <label>
                                                    Inventory Lot *
                                                </label>

                                                <select
                                                    value={createForm.lotId}
                                                    onChange={(event) =>
                                                        setCreateForm((current) => ({
                                                            ...current,
                                                            lotId: event.target.value
                                                        }))
                                                    }
                                                    disabled={!selectedReceipt}
                                                    required
                                                >
                                                    <option value="">
                                                        {selectedReceipt
                                                            ? "Select lot from receipt"
                                                            : "Select a goods receipt first"}
                                                    </option>

                                                    {receiptLots.map((lot) => (
                                                        <option
                                                            key={lot.lotId}
                                                            value={lot.lotId}
                                                        >
                                                            {lot.itemCode}
                                                            {" - "}
                                                            {lot.itemName}
                                                            {" | Batch: "}
                                                            {lot.batchCode || "N/A"}
                                                            {" | "}
                                                            {lot.qualityStatus || "N/A"}
                                                        </option>
                                                    ))}
                                                </select>

                                                {selectedReceipt &&
                                                    receiptLots.length === 0 && (
                                                        <small>
                                                            This receipt does not contain any lot-linked lines.
                                                        </small>
                                                    )}
                                            </div>
                                        </>
                                    )}

                                    {createForm.inspectionType !== "RECEIVING" && (
                                        <>
                                            <div className="quality-field">
                                                <label>Production Order ID *</label>

                                                <input
                                                    type="number"
                                                    min="1"
                                                    value={
                                                        createForm.productionOrderId
                                                    }
                                                    onChange={(event) =>
                                                        setCreateForm((current) => ({
                                                            ...current,
                                                            productionOrderId:
                                                                event.target.value
                                                        }))
                                                    }
                                                    placeholder="Enter production order ID"
                                                    required
                                                />
                                            </div>

                                            <div className="quality-field full-width">
                                                <label>Inventory Lot *</label>

                                                <select
                                                    value={createForm.lotId}
                                                    onChange={(event) =>
                                                        setCreateForm((current) => ({
                                                            ...current,
                                                            lotId: event.target.value
                                                        }))
                                                    }
                                                    required
                                                >
                                                    <option value="">
                                                        Select inventory lot
                                                    </option>

                                                    {lots.map((lot) => (
                                                        <option
                                                            key={lot.lotId}
                                                            value={lot.lotId}
                                                        >
                                                            {lot.itemCode}
                                                            {" - "}
                                                            {lot.itemName}
                                                            {" | "}
                                                            {lot.batchCode}
                                                            {" | "}
                                                            {lot.qualityStatus}
                                                        </option>
                                                    ))}
                                                </select>
                                            </div>
                                        </>
                                    )}

                                    <div className="quality-field full-width">
                                        <label>Remarks</label>

                                        <textarea
                                            value={createForm.remarks}
                                            onChange={(event) =>
                                                setCreateForm((current) => ({
                                                    ...current,
                                                    remarks: event.target.value
                                                }))
                                            }
                                            placeholder="Enter inspection remarks..."
                                        />
                                    </div>
                                </div>
                            </div>

                            <div className="quality-modal-footer">
                                <button
                                    type="button"
                                    className="quality-secondary-btn"
                                    onClick={closeCreateForm}
                                    disabled={saving}
                                >
                                    Cancel
                                </button>

                                <button
                                    type="submit"
                                    className="quality-primary-btn"
                                    disabled={
                                        saving ||
                                        (createForm.inspectionType === "RECEIVING" &&
                                            (!selectedReceipt || receiptLots.length === 0))
                                    }
                                >
                                    {saving
                                        ? "Creating..."
                                        : "Create Inspection"}
                                </button>
                            </div>
                        </form>
                    </div>
                </div>
            )}

            <div className="quality-panel">
                <div className="quality-panel-header">
                    <h2>Inspection Records</h2>

                    <button
                        type="button"
                        className="quality-secondary-btn"
                        onClick={loadInitialData}
                        disabled={loading}
                    >
                        {loading ? "Refreshing..." : "Refresh"}
                    </button>
                </div>

                <div className="quality-toolbar">
                    <div className="quality-field">
                        <label>Search</label>
                        <input
                            type="search"
                            value={search}
                            onChange={(event) =>
                                setSearch(event.target.value)
                            }
                            placeholder="Search item, batch, or inspection..."
                        />
                    </div>

                    <div className="quality-field">
                        <label>Result</label>
                        <select
                            value={statusFilter}
                            onChange={(event) =>
                                setStatusFilter(event.target.value)
                            }
                        >
                            <option value="ALL">All Results</option>
                            <option value="PENDING">Pending</option>
                            <option value="APPROVED">Approved</option>
                            <option value="REJECTED">Rejected</option>
                            <option value="QUARANTINED">Quarantined</option>
                        </select>
                    </div>
                </div>

                {loading ? (
                    <p>Loading inspections...</p>
                ) : filteredInspections.length === 0 ? (
                    <p className="quality-empty">
                        No inspection records found.
                    </p>
                ) : (
                    <div className="quality-table-wrapper">
                        <table className="quality-table">
                            <thead>
                                <tr>
                                    <th>ID</th>
                                    <th>Item</th>
                                    <th>Batch</th>
                                    <th>Type</th>
                                    <th>Inspection Date</th>
                                    <th>Result</th>
                                    <th>Action</th>
                                </tr>
                            </thead>

                            <tbody>
                                {filteredInspections.map((inspection) => (
                                    <tr key={inspection.inspectionId}>
                                        <td>
                                            QI-{inspection.inspectionId}
                                        </td>

                                        <td>
                                            <strong>
                                                {inspection.itemCode}
                                            </strong>
                                            <small>
                                                {inspection.itemName}
                                            </small>
                                        </td>

                                        <td>
                                            {inspection.lotBatchCode || "-"}
                                        </td>

                                        <td>
                                            {inspection.inspectionType}
                                        </td>

                                        <td>
                                            {formatDate(
                                                inspection.inspectionDate
                                            )}
                                        </td>

                                        <td>
                                            <span
                                                className={`quality-status ${statusClass(
                                                    inspection.overallResult
                                                )}`}
                                            >
                                                {inspection.overallResult}
                                            </span>
                                        </td>

                                        <td>
                                            <button
                                                type="button"
                                                className="quality-view-btn"
                                                onClick={() =>
                                                    loadInspectionDetails(
                                                        inspection.inspectionId
                                                    )
                                                }
                                            >
                                                View
                                            </button>
                                        </td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    </div>
                )}
            </div>

            {selectedInspection && (
                <div
                    className="quality-detail-backdrop"
                    onClick={() => setSelectedInspection(null)}
                >
                    <div
                        className="quality-detail-modal"
                        onClick={(event) => event.stopPropagation()}
                    >
                        <div className="quality-panel-header">
                            <div>
                                <h2>
                                    Inspection QI-
                                    {selectedInspection.inspectionId}
                                </h2>

                                <p>
                                    {selectedInspection.itemCode}
                                    {" - "}
                                    {selectedInspection.itemName}
                                </p>
                            </div>

                            <button
                                type="button"
                                className="quality-secondary-btn"
                                onClick={() => setSelectedInspection(null)}
                            >
                                Close Details
                            </button>
                        </div>

                        <div className="quality-details-grid">
                            <div>
                                <label>Batch Code</label>
                                <strong>
                                    {selectedInspection.lotBatchCode || "-"}
                                </strong>
                            </div>

                            <div>
                                <label>Inspection Type</label>
                                <strong>
                                    {selectedInspection.inspectionType}
                                </strong>
                            </div>

                            <div>
                                <label>Inspection Date</label>
                                <strong>
                                    {formatDate(
                                        selectedInspection.inspectionDate
                                    )}
                                </strong>
                            </div>

                            <div>
                                <label>Goods Receipt</label>
                                <strong>
                                    {selectedInspection.receiptId
                                        ? `Receipt ID: ${selectedInspection.receiptId}`
                                        : "-"}
                                </strong>
                            </div>

                            <div>
                                <label>Overall Result</label>
                                <span
                                    className={`quality-status ${statusClass(
                                        selectedInspection.overallResult
                                    )}`}
                                >
                                    {selectedInspection.overallResult}
                                </span>
                            </div>

                            <div>
                                <label>Remarks</label>
                                <strong>
                                    {selectedInspection.remarks || "-"}
                                </strong>
                            </div>
                        </div>

                        <h3>Inspection Measurements</h3>

                        {selectedInspection.lines?.length > 0 ? (
                            <div className="quality-table-wrapper">
                                <table className="quality-table">
                                    <thead>
                                        <tr>
                                            <th>Parameter</th>
                                            <th>Measured Value</th>
                                            <th>Minimum</th>
                                            <th>Maximum</th>
                                            <th>Unit</th>
                                            <th>Result</th>
                                            <th>Remarks</th>
                                        </tr>
                                    </thead>

                                    <tbody>
                                        {selectedInspection.lines.map((line) => (
                                            <tr
                                                key={line.inspectionLineId}
                                            >
                                                <td>
                                                    <strong>
                                                        {line.parameterCode}
                                                    </strong>
                                                    <small>
                                                        {line.parameterName}
                                                    </small>
                                                </td>

                                                <td>
                                                    {line.measuredValue ?? "-"}
                                                </td>

                                                <td>
                                                    {line.minimumValue ?? "-"}
                                                </td>

                                                <td>
                                                    {line.maximumValue ?? "-"}
                                                </td>

                                                <td>
                                                    {line.unitOfMeasure || "-"}
                                                </td>

                                                <td>
                                                    <span
                                                        className={`quality-status ${statusClass(
                                                            line.result
                                                        )}`}
                                                    >
                                                        {line.result || "PENDING"}
                                                    </span>
                                                </td>

                                                <td>
                                                    {line.remarks || "-"}
                                                </td>
                                            </tr>
                                        ))}
                                    </tbody>
                                </table>
                            </div>
                        ) : (
                            <p className="quality-empty">
                                No measurements have been recorded.
                            </p>
                        )}

                        {selectedInspection.overallResult === "PENDING" && (
                            <>
                                <div className="quality-divider" />

                                <h3>Add Inspection Measurement</h3>

                                <form onSubmit={handleAddLine}>
                                    <div className="quality-form-grid">
                                        <div className="quality-field full-width">
                                            <label>
                                                Quality Parameter *
                                            </label>

                                            <select
                                                value={lineForm.parameterId}
                                                onChange={(event) =>
                                                    setLineForm((current) => ({
                                                        ...current,
                                                        parameterId:
                                                            event.target.value
                                                    }))
                                                }
                                                required
                                            >
                                                <option value="">
                                                    Select parameter
                                                </option>

                                                {parameters.map((parameter) => (
                                                    <option
                                                        key={parameter.parameterId}
                                                        value={parameter.parameterId}
                                                    >
                                                        {parameter.parameterCode}
                                                        {" - "}
                                                        {parameter.parameterName}
                                                    </option>
                                                ))}
                                            </select>
                                        </div>

                                        {selectedParameter && (
                                            <div className="quality-parameter-info">
                                                <strong>
                                                    {selectedParameter.parameterName}
                                                </strong>

                                                <span>
                                                    Unit:{" "}
                                                    {selectedParameter.unitOfMeasure ||
                                                        "Not specified"}
                                                </span>

                                                {selectedParameter.description && (
                                                    <p>
                                                        {selectedParameter.description}
                                                    </p>
                                                )}
                                            </div>
                                        )}

                                        <div className="quality-field">
                                            <label>Measured Value</label>

                                            <input
                                                type="number"
                                                step="any"
                                                value={lineForm.measuredValue}
                                                onChange={(event) =>
                                                    setLineForm((current) => ({
                                                        ...current,
                                                        measuredValue:
                                                            event.target.value
                                                    }))
                                                }
                                                placeholder="Measured value"
                                            />
                                        </div>

                                        <div className="quality-field">
                                            <label>
                                                Minimum Accepted Value
                                            </label>

                                            <input
                                                type="number"
                                                step="any"
                                                value={lineForm.minimumValue}
                                                onChange={(event) =>
                                                    setLineForm((current) => ({
                                                        ...current,
                                                        minimumValue:
                                                            event.target.value
                                                    }))
                                                }
                                            />
                                        </div>

                                        <div className="quality-field">
                                            <label>
                                                Maximum Accepted Value
                                            </label>

                                            <input
                                                type="number"
                                                step="any"
                                                value={lineForm.maximumValue}
                                                onChange={(event) =>
                                                    setLineForm((current) => ({
                                                        ...current,
                                                        maximumValue:
                                                            event.target.value
                                                    }))
                                                }
                                            />
                                        </div>

                                        <div className="quality-field full-width">
                                            <label>Remarks</label>

                                            <textarea
                                                value={lineForm.remarks}
                                                onChange={(event) =>
                                                    setLineForm((current) => ({
                                                        ...current,
                                                        remarks:
                                                            event.target.value
                                                    }))
                                                }
                                            />
                                        </div>
                                    </div>

                                    <button
                                        type="submit"
                                        className="quality-primary-btn"
                                        disabled={addingLine}
                                    >
                                        {addingLine
                                            ? "Adding..."
                                            : "Add Measurement"}
                                    </button>
                                </form>

                                <div className="quality-divider" />

                                <h3>Finalize Inspection</h3>

                                <form onSubmit={handleFinalize}>
                                    <div className="quality-form-grid">
                                        <div className="quality-field">
                                            <label>
                                                Lot Quality Status *
                                            </label>

                                            <select
                                                value={
                                                    finalizeForm.lotQualityStatus
                                                }
                                                onChange={(event) =>
                                                    setFinalizeForm((current) => ({
                                                        ...current,
                                                        lotQualityStatus:
                                                            event.target.value
                                                    }))
                                                }
                                            >
                                                <option value="APPROVED">
                                                    Approved
                                                </option>

                                                <option value="REJECTED">
                                                    Rejected
                                                </option>

                                                <option value="QUARANTINED">
                                                    Quarantined
                                                </option>
                                            </select>
                                        </div>

                                        <div className="quality-field">
                                            <label>Reason</label>

                                            <input
                                                value={finalizeForm.reason}
                                                onChange={(event) =>
                                                    setFinalizeForm((current) => ({
                                                        ...current,
                                                        reason: event.target.value
                                                    }))
                                                }
                                                placeholder="Reason for quality decision"
                                            />
                                        </div>

                                        <div className="quality-field full-width">
                                            <label>Final Remarks</label>

                                            <textarea
                                                value={finalizeForm.remarks}
                                                onChange={(event) =>
                                                    setFinalizeForm((current) => ({
                                                        ...current,
                                                        remarks: event.target.value
                                                    }))
                                                }
                                            />
                                        </div>
                                    </div>

                                    <button
                                        type="submit"
                                        className="quality-primary-btn"
                                        disabled={finalizing}
                                    >
                                        {finalizing
                                            ? "Finalizing..."
                                            : "Finalize Inspection"}
                                    </button>
                                </form>
                            </>
                        )}
                    </div>
                </div>
            )}
        </div>
    );
}
