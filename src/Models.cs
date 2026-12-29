namespace SeeMe;

internal sealed record Model(string File, string Url, long Bytes, string Sha256);

internal static class Models
{
    public static readonly Model FaceProto = new(
        "deploy.prototxt",
        "https://raw.githubusercontent.com/opencv/opencv/master/samples/dnn/face_detector/deploy.prototxt",
        28104, "DCD661DC48FC9DE0A341DB1F666A2164EA63A67265C7F779BC12D6B3F2FA67E9");
    public static readonly Model Profile = new(
        "haarcascade_profileface.xml",
        "https://raw.githubusercontent.com/opencv/opencv/4.x/data/haarcascades/haarcascade_profileface.xml",
        828514, "B39A4A3BE45539DB146A7FC1D3E761A292C196EB88421185E6A615B3055E612D");
    public static readonly Model FaceModel = new(
        "res10_300x300_ssd_iter_140000.caffemodel",
        "https://github.com/opencv/opencv_3rdparty/raw/dnn_samples_face_detector_20170830/res10_300x300_ssd_iter_140000.caffemodel",
        10666211, "2A56A11A57A4A295956B0660B4A3D76BBDCA2206C4961CEA8EFE7D95C7CB2F2D");
    public static readonly Model PersonCfg = new(
        "yolov4-tiny.cfg",
        "https://raw.githubusercontent.com/AlexeyAB/darknet/master/cfg/yolov4-tiny.cfg",
        3231, "F858E3724962EEDF3AC44E3B6CB3F0C3D9ED067C306BB831F539C578B924C90E");
    public static readonly Model PersonWeights = new(
        "yolov4-tiny.weights",
        "https://github.com/AlexeyAB/darknet/releases/download/darknet_yolo_v4_pre/yolov4-tiny.weights",
        24251276, "CF9FBFD0F6D4869B35762F56100F50ED05268084078805F0E7989EFE5BB8CA87");
    public static readonly Model HandCfg = new(
        "cross-hands-yolov4-tiny.cfg",
        "https://github.com/cansik/yolo-hand-detection/releases/download/pretrained/cross-hands-yolov4-tiny.cfg",
        3296, "0EFFEEB1B14A67EA36FA8F4DCC6C3F9E0988401CBEDCC4F543A09FB6697A8DD8");
    public static readonly Model HandWeights = new(
        "cross-hands-yolov4-tiny.weights",
        "https://github.com/cansik/yolo-hand-detection/releases/download/pretrained/cross-hands-yolov4-tiny.weights",
        23521316, "BCB27A5772A17D55F6C27B353639A5F5ED0F513EA1763D07EF818E5F786D7B06");
    public static readonly Model HandPose = new(
        "handpose_estimation_mediapipe_2023feb.onnx",
        "https://huggingface.co/opencv/handpose_estimation_mediapipe/resolve/main/handpose_estimation_mediapipe_2023feb.onnx?download=true",
        4099621, "DB0898AE717B76B075D9BF563AF315B29562E11F8DF5027A1EF07B02BEF6D81C");
    public static readonly Model Lbf = new(
        "lbfmodel.yaml",
        "https://github.com/kurnianggoro/GSOC2017/raw/master/data/lbfmodel.yaml",
        56375857, "70DD8B1657C42D1595D6BD13D97D932877B3BED54A95D3C4733A0F740D1FD66B");
    public static readonly Model[] All = [FaceProto, Profile, FaceModel, PersonCfg, PersonWeights, HandCfg, HandWeights, HandPose, Lbf];
}
