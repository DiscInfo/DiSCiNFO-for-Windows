/* DiSCiNFO helper (LGPL-2.1-or-later): emit frame quality and pixels as one framed record.
 * Build against the same FFmpeg 7.1.1 libraries as DiSCiNFO. MPEG video only.
 * stdout: JSON line + `bytes` gray bytes per frame, then a JSON end record.
 * Bad frames carry metadata but no pixels; stderr is diagnostic only.
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#ifdef _WIN32
#include <io.h>
#include <fcntl.h>
#endif
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
#include <libavutil/frame.h>
#include <libavutil/imgutils.h>
#include <libavutil/error.h>
#include <libswscale/swscale.h>

#define LIMIT 180
typedef struct {
    AVCodecContext *decoder;
    AVFrame *frame;
    struct SwsContext *scale;
    int count, send_errors, receive_errors;
} State;

static int emit(State *s) {
    AVFrame *f=s->frame;
    int w=f->width,h=f->height;
    if(w<=0 || h<=0 || w>4096 || h>2160)return AVERROR_INVALIDDATA;
    int bad=(f->flags & (AV_FRAME_FLAG_CORRUPT|AV_FRAME_FLAG_DISCARD)) || f->decode_error_flags;
    int bytes=bad?0:w*h;
    uint8_t *gray=NULL;
    if(!bad) {
        s->scale=sws_getCachedContext(s->scale,w,h,f->format,w,h,AV_PIX_FMT_GRAY8,
                                      SWS_BICUBIC,NULL,NULL,NULL);
        if(!s->scale)return AVERROR(ENOMEM);
        const int *coeff=sws_getCoefficients(SWS_CS_DEFAULT);
        if(sws_setColorspaceDetails(s->scale,coeff,f->color_range==AVCOL_RANGE_JPEG,
                                    coeff,1,0,1<<16,1<<16)<0)return AVERROR_INVALIDDATA;
        gray=av_malloc(bytes);
        if(!gray)return AVERROR(ENOMEM);
        uint8_t *dst[4]={gray,NULL,NULL,NULL};int stride[4]={w,0,0,0};
        if(sws_scale(s->scale,(const uint8_t *const *)f->data,f->linesize,0,h,dst,stride)!=h) {
            av_free(gray);return AVERROR_INVALIDDATA;
        }
    }
    AVRational sar=f->sample_aspect_ratio;
    if(sar.num<=0 || sar.den<=0)sar=(AVRational){1,1};
    int ret=printf("{\"index\":%d,\"w\":%d,\"h\":%d,\"sar_num\":%d,\"sar_den\":%d,"
        "\"flags\":%d,\"decode_error_flags\":%d,\"pict_type\":%d,\"bytes\":%d}\n",
        s->count,w,h,sar.num,sar.den,f->flags,f->decode_error_flags,f->pict_type,bytes);
    if(ret<0 || (bytes && fwrite(gray,1,bytes,stdout)!=(size_t)bytes))ret=AVERROR(EIO);
    else ret=0;
    av_free(gray);s->count++;return ret;
}

static int drain(State *s) {
    while(s->count<LIMIT) {
        int ret=avcodec_receive_frame(s->decoder,s->frame);
        if(ret==AVERROR(EAGAIN) || ret==AVERROR_EOF)return 0;
        if(ret==AVERROR_INVALIDDATA) {s->receive_errors++;return 0;}
        if(ret<0)return ret;
        ret=emit(s);av_frame_unref(s->frame);
        if(ret<0)return ret;
    }
    return 0;
}

int main(int argc,char **argv) {
#ifdef _WIN32
    if (_setmode(_fileno(stdin), _O_BINARY) < 0 ||
        _setmode(_fileno(stdout), _O_BINARY) < 0) return 1;
#endif
    if(argc==2 && !strcmp(argv[1],"--version")) {
        printf("frame_decode protocol=1 FFmpeg=%s avcodec=%u\n",av_version_info(),avcodec_version());return 0;
    }
    if(argc!=2 || (strcmp(argv[1],"nokey") && strcmp(argv[1],"default"))) {
        fprintf(stderr,"Usage: frame_decode nokey|default < bounded.mpg\n");return 2;
    }
    av_log_set_level(AV_LOG_ERROR);
    AVFormatContext *input=NULL;AVPacket *packet=NULL;State s={0};int ret=0;
    if((ret=avformat_open_input(&input,"pipe:0",av_find_input_format("mpeg"),NULL))<0)goto done;
    if((ret=avformat_find_stream_info(input,NULL))<0)goto done;
    int stream=av_find_best_stream(input,AVMEDIA_TYPE_VIDEO,-1,-1,NULL,0);
    if(stream<0) {ret=stream;goto done;}
    AVCodecParameters *par=input->streams[stream]->codecpar;
    if(par->codec_id!=AV_CODEC_ID_MPEG1VIDEO && par->codec_id!=AV_CODEC_ID_MPEG2VIDEO) {
        ret=AVERROR_DECODER_NOT_FOUND;goto done;
    }
    const AVCodec *codec=avcodec_find_decoder(par->codec_id);
    if(!codec) {ret=AVERROR_DECODER_NOT_FOUND;goto done;}
    s.decoder=avcodec_alloc_context3(codec);s.frame=av_frame_alloc();packet=av_packet_alloc();
    if(!s.decoder || !s.frame || !packet) {ret=AVERROR(ENOMEM);goto done;}
    if((ret=avcodec_parameters_to_context(s.decoder,par))<0)goto done;
    s.decoder->thread_count=1;
    s.decoder->skip_frame=!strcmp(argv[1],"nokey")?AVDISCARD_NONKEY:AVDISCARD_DEFAULT;
    if((ret=avcodec_open2(s.decoder,codec,NULL))<0)goto done;
    while(s.count<LIMIT) {
        ret=av_read_frame(input,packet);
        if(ret==AVERROR_EOF)break;
        if(ret<0)goto done;
        if(packet->stream_index==stream) {
            ret=avcodec_send_packet(s.decoder,packet);
            if(ret==AVERROR(EAGAIN)) {
                if((ret=drain(&s))<0)goto done;
                if(s.count<LIMIT)ret=avcodec_send_packet(s.decoder,packet);
            }
            if(ret==AVERROR_INVALIDDATA) {s.send_errors++;ret=0;}
            if(ret<0)goto done;
            if((ret=drain(&s))<0)goto done;
        }
        av_packet_unref(packet);
    }
    if(s.count<LIMIT) {
        ret=avcodec_send_packet(s.decoder,NULL);
        if(ret<0 && ret!=AVERROR_EOF)goto done;
        if((ret=drain(&s))<0)goto done;
    }
    ret=0;
    if(printf("{\"end\":true,\"protocol\":1,\"decoded\":%d,\"send_errors\":%d,\"receive_errors\":%d,\"capped\":%s}\n",
              s.count,s.send_errors,s.receive_errors,s.count==LIMIT?"true":"false")<0 || fflush(stdout))ret=AVERROR(EIO);
done:
    if(ret<0) {char message[AV_ERROR_MAX_STRING_SIZE];av_strerror(ret,message,sizeof(message));fprintf(stderr,"frame_decode: %s\n",message);}
    sws_freeContext(s.scale);av_frame_free(&s.frame);avcodec_free_context(&s.decoder);
    av_packet_free(&packet);avformat_close_input(&input);
    return ret<0?1:0;
}
