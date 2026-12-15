"""Optional maintainer check with onnx==1.17.0. No downloads or file changes."""
from hashlib import sha256
from pathlib import Path

import onnx


CACHE = Path(__file__).resolve().parents[1] / "artifacts" / "translation-check"
DECODER = "decoder_model_merged_quantized.onnx"
ENCODER = "encoder_model_quantized.onnx"


def shared_projection(graph):
    """Factor identical suffixes out of the cached and uncached branches."""
    conditional = graph.node[-1]
    assert conditional.op_type == "If" and conditional.output[0] == "logits"
    assert len(conditional.attribute) == 2
    projection = None
    for attribute in conditional.attribute:
        branch = attribute.g
        producers = {name: node for node in branch.node for name in node.output}
        add = producers[branch.output[0].name]
        multiply = producers[add.input[0]]
        dequantize = producers[multiply.input[1]]
        transpose = producers[dequantize.input[0]]
        nodes = [transpose, dequantize, multiply, add]
        assert [n.op_type for n in nodes] == ["Transpose", "DequantizeLinear", "MatMul", "Add"]
        hidden = multiply.input[0]
        assert hidden in producers and transpose.input[0] == "model.shared.weight_merged_0_quantized"
        for node in nodes:
            branch.node.remove(node)
        if projection is None:
            projection = nodes
        else:
            transpose.name = projection[0].name
            assert nodes == projection
        branch.output[0].name = hidden
        branch.output[0].type.tensor_type.shape.dim[-1].dim_value = 512
        obsolete = {hidden, *(n.output[0] for n in nodes)}
        for value in list(branch.value_info):
            if value.name in obsolete:
                branch.value_info.remove(value)
    conditional.output[0] = "hidden"
    projection[2].input[0] = "hidden"
    graph.node.extend(projection)


def verify(direction):
    source = CACHE / direction
    model = onnx.load(source / DECODER)
    tensor = next(t for t in model.graph.initializer if t.name == "model.shared.weight_merged_0_quantized")
    encoder = (source / ENCODER).read_bytes()
    assert len(tensor.raw_data) == 33280512
    assert encoder.find(tensor.raw_data) == encoder.rfind(tensor.raw_data) == 302190
    onnx.external_data_helper.set_external_data(tensor, ENCODER, 302190, len(tensor.raw_data))
    tensor.ClearField("raw_data")
    shared_projection(model.graph)
    expected = model.SerializeToString()
    actual = (CACHE / "shared" / direction / DECODER).read_bytes()
    if actual != expected:
        raise ValueError(f"{direction} differs from the ONNX reference")
    onnx.external_data_helper.load_external_data_for_model(model, str(source))
    onnx.checker.check_model(model)
    print(direction, len(actual), sha256(actual).hexdigest())


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Enable Python assertions to run this check.")
    for language in ("zh-en", "en-zh"):
        verify(language)
