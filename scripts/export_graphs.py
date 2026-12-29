"""Regenerate weight-free ONNX graphs from verified See Me model files.
Run with Python 3, onnx 1.19.1 and opencv-python-headless 4.10.0.84.
The app itself never invokes Python.
"""
from pathlib import Path
from math import prod
import argparse
import hashlib
import re

import cv2
import onnx
from onnx import helper as h, TensorProto as T

ROOT = Path(__file__).resolve().parent.parent
parser = argparse.ArgumentParser()
parser.add_argument("models", type=Path)
args = parser.parse_args()
out = ROOT / "src" / "Graphs"
out.mkdir(exist_ok=True)
catalog = (ROOT / "src" / "Models.cs").read_text(encoding="utf-8")


def verified(name):
    data = (args.models / name).read_bytes()
    entry = re.search(r'"' + re.escape(name) + r'",\s*"[^"]+",\s*\d+,\s*"([A-F0-9]{64})"', catalog)
    if not entry or hashlib.sha256(data).hexdigest().upper() != entry[1]:
        raise ValueError(f"Unexpected version of {name}")
    return data


class Graph:
    def __init__(self, weights):
        self.weights = weights
        self.nodes = []
        self.init = []

    def external(self, name, dims, offset):
        t = T(name=name, dims=dims, data_type=T.FLOAT, data_location=T.EXTERNAL)
        for key, value in [("location", self.weights), ("offset", offset), ("length", 4 * prod(dims))]:
            t.external_data.add(key=key, value=str(value))
        self.init.append(t)
        return name

    def constant(self, name, values, kind=T.INT64):
        self.init.append(h.make_tensor(name, kind, [len(values)], values))
        return name

    def op(self, op, *inputs, **attrs):
        name = f"v{len(self.nodes)}"
        self.nodes.append(h.make_node(op, list(inputs), [name], **attrs))
        return name

    def save(self, name, input_shape, outputs):
        def tensor(key, shape):
            return h.make_tensor_value_info(key, T.FLOAT, shape)
        graph = h.make_graph(self.nodes, name, [tensor("input", input_shape)],
                             [tensor(k, dims) for k, dims in outputs], self.init)
        model = h.make_model(graph, opset_imports=[h.make_opsetid("", 13)], ir_version=8)
        # Write only graph structure. Weights stay in the original checked files.
        (out / (name + ".onnx")).write_bytes(model.SerializeToString())


def person():
    cfg = verified("yolov4-tiny.cfg").decode()
    cfg = re.sub("#.*", "", cfg)
    blocks = re.split(r"\[([a-z]+)\]", cfg)
    g = Graph("yolov4-tiny.weights")
    cursor = 20  # Darknet version and 64-bit training counter
    layers, outputs = [], []
    x, channels, size = "input", 3, 416
    for index, (kind, body) in enumerate(zip(blocks[3::2], blocks[4::2])):
        params = dict(re.findall(r"^(\w+)\s*=\s*([^\n]+)", body, flags=re.M))

        def read(key, *dims):
            nonlocal cursor
            value = g.external(f"layer{index}_{key}", dims, cursor)
            cursor += 4 * prod(dims)
            return value

        if kind == "convolutional":
            filters, k, step = (int(params[v]) for v in ("filters", "size", "stride"))
            bias = read("bias", filters)
            norm = params.get("batch_normalize") == "1"
            if norm:
                scale, mean, var = (read(v, filters) for v in ("scale", "mean", "var"))
            kernel = read("kernel", filters, channels, k, k)
            x = g.op("Conv", x, kernel, *([] if norm else [bias]),
                     pads=[k // 2] * 4, strides=[step] * 2, kernel_shape=[k, k])
            if norm:
                x = g.op("BatchNormalization", x, scale, bias, mean, var, epsilon=1e-6)
            if params["activation"] == "leaky":
                x = g.op("LeakyRelu", x, alpha=0.1)
            size //= step
            channels = filters
        elif kind == "route":
            refs = [layers[int(n)] for n in params["layers"].split(",")]
            x, channels, size = refs[0]
            if len(refs) > 1:
                x = g.op("Concat", *[ref[0] for ref in refs], axis=1)
                channels = sum(ref[1] for ref in refs)
            if "groups" in params:
                assert params["groups"] == "2" and params["group_id"] == "1"
                x = g.op("Slice", x, g.constant(f"start{index}", [channels // 2]),
                         g.constant(f"end{index}", [channels]), g.constant(f"axis{index}", [1]))
                channels //= 2
        elif kind == "maxpool":
            x = g.op("MaxPool", x, kernel_shape=[2, 2], strides=[2, 2])
            size //= 2
        elif kind == "upsample":
            x = g.op("Resize", x, "", g.constant("scales", [1, 1, 2, 2], T.FLOAT),
                     mode="nearest", coordinate_transformation_mode="asymmetric", nearest_mode="floor")
            size *= 2
        elif kind == "yolo":
            assert params["classes"] == "80" and int(params["num"]) == 6
            # The CPU decoder only consumes the box, objectness and class 0.
            rows = [a * 85 + c for a in range(3) for c in range(6)]
            scores = g.op("Gather", x, g.constant(f"person{index}", rows), axis=1)
            outputs.append((scores, [1, 18, size, size]))
        else:
            raise ValueError(kind)
        layers.append((x, channels, size))
    assert cursor == len(verified(g.weights))
    assert [dims[-1] for _, dims in outputs] == [13, 26]
    g.save("person", [1, 3, 416, 416], outputs)


def face():
    # Read shape metadata with the same OpenCV version as See Me. The tensors
    # are stored verbatim inside the pinned Caffe protobuf, including biases.
    g = Graph("res10_300x300_ssd_iter_140000.caffemodel")
    raw = verified(g.weights)
    cfg = verified("deploy.prototxt").decode()
    net = cv2.dnn.readNetFromCaffe(str(args.models / "deploy.prototxt"), str(args.models / g.weights))
    layers = {"data": "input"}
    outputs = []
    definitions = cfg.split("layer {")[1:]
    for i, definition in enumerate(definitions):
        def value(key, default=0):
            m = re.search(r"\b" + key + r':\s*"?([\w.]+)', definition)
            return m[1] if m else default

        name, kind, top = value("name"), value("type"), value("top")
        if kind not in ("Convolution", "BatchNorm", "Scale", "ReLU", "Pooling", "Eltwise", "Normalize"):
            continue
        bottom = [layers[v] for v in re.findall(r'bottom: "(.*?)"', definition)]
        x = bottom[0]
        blobs = net.getLayer(name).blobs

        def external(key, blob, dims=None):
            pos = raw.index(blob.tobytes())
            return g.external(name + key, dims or [blob.size], pos)

        if kind == "Convolution":
            w = external("_w", blobs[0], blobs[0].shape)
            bias = [external("_b", blobs[1])] if len(blobs) > 1 else []
            y = g.op("Conv", x, w, *bias, pads=[int(value("pad"))] * 4,
                     strides=[int(value("stride", 1))] * 2,
                     dilations=[int(value("dilation", 1))] * 2,
                     kernel_shape=[int(value("kernel_size"))] * 2)
            if name.endswith(("_mbox_loc", "_mbox_conf")):
                # The original OpenCV SSD head still handles priors, softmax,
                # box decoding and non-maximum suppression.
                g.nodes[-1].output[0] = name
                y = name
                outputs.append((name, [1, blobs[0].shape[0], None, None]))
        elif kind == "BatchNorm":
            scale_name = re.search(r'name: "(.*?)"', definitions[i + 1])[1]
            assert 'type: "Scale"' in definitions[i + 1]
            gamma, beta = net.getLayer(scale_name).blobs
            factor = g.op("Reciprocal", external("_factor", blobs[2]))
            mean = g.op("Mul", external("_mean", blobs[0]), factor)
            var = g.op("Mul", external("_var", blobs[1]), factor)
            y = g.op("BatchNormalization", x, external("_gamma", gamma),
                     external("_beta", beta), mean, var, epsilon=1e-5)
        elif kind == "Scale":
            y = x  # already folded into the preceding BatchNorm
        elif kind == "ReLU":
            y = g.op("Relu", x)
        elif kind == "Pooling":
            y = g.op("MaxPool", x, kernel_shape=[3, 3], strides=[2, 2], ceil_mode=1)
        elif kind == "Eltwise":
            y = g.op("Add", *bottom)
        elif kind == "Normalize":
            norm = g.op("ReduceL2", x, axes=[1], keepdims=1)
            y = g.op("Mul", g.op("Div", x, g.op("Max", norm, g.constant("eps", [1e-10], T.FLOAT))),
                     external("_scale", blobs[0], [1, blobs[0].size, 1, 1]))
        layers[top] = y
    assert len(outputs) == 12
    g.save("face", [1, 3, "height", 640], outputs)


person()
face()
