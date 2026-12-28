using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaPair
{
    // The private IPv4 pairing URL fits one QR version 4-L byte-mode block:
    // 80 data codewords, 20 parity codewords and 7 remainder bits.
    internal sealed class PairingQr
    {
        const int Size=33, Quiet=4;
        readonly bool?[,] layout=new bool?[Size,Size];

        PairingQr()
        {
            for (int i=0;i<Size;++i) layout[6,i]=layout[i,6]=(i%2)==0;
            Finder(3,3);
            Finder(Size-4,3);
            Finder(3,Size-4);
            for (int x=-2;x<=2;++x)
                for (int y=-2;y<=2;++y)
                    layout[26+x,26+y]=Math.Max(Math.Abs(x),Math.Abs(y))!=1;
        }

        void Finder(int cx,int cy)
        {
            for (int x=Math.Max(0,cx-4);x<=Math.Min(Size-1,cx+4);++x)
                for (int y=Math.Max(0,cy-4);y<=Math.Min(Size-1,cy+4);++y) {
                    int ring=Math.Max(Math.Abs(x-cx),Math.Abs(y-cy));
                    layout[x,y]=ring!=4 && ring!=2;
                }
        }

        void Format(int mask)
        {
            int value=8+mask;
            int remainder=value<<10;
            for (int i=14;i>=10;--i)
                if ((remainder & (1<<i))!=0) remainder^=0x537<<(i-10);
            int bits=((value<<10)|remainder)^0x5412;
            for (int i=0;i<15;++i) {
                bool bit=(bits&(1<<i))!=0;
                if (i<8) {
                    layout[8,i<6 ? i : i+1]=bit;
                    layout[Size-1-i,8]=bit;
                } else {
                    layout[i==8 ? 7 : 14-i,8]=bit;
                    layout[8,Size-15+i]=bit;
                }
            }
            layout[8,Size-8]=true;
        }

        // GF(256) multiplication for the QR Reed-Solomon parity symbols.
        static int Product(int a,int b)
        {
            int result=0;
            while (b!=0) {
                if ((b&1)!=0) result^=a;
                b>>=1;
                a<<=1;
                if (a>=256) a^=0x11d;
            }
            return result;
        }

        static int[] Encode(string value)
        {
            if (String.IsNullOrEmpty(value) || value.Length>78) throw new ArgumentException("value");
            int[] msg=new int[100];
            msg[0]=0x40|(value.Length>>4);
            msg[1]=(value.Length&15)<<4;
            int n=1;
            foreach (char c in value) {
                if (c<33 || c>126) throw new ArgumentException("value");
                msg[n++]|=c>>4;
                msg[n]=(c&15)<<4;
            }
            // The low nibble already contains the terminator.
            for (int i=n+1;i<80;i++) msg[i]=((i-n)%2)==1 ? 236 : 17;
            int[] polynomial=new int[21];
            polynomial[0]=1;
            int power=1;
            for (int i=1;i<=20;i++) {
                for (int j=i;j>0;j--) polynomial[j]^=Product(polynomial[j-1],power);
                power=Product(power,2);
            }
            var work=(int[])msg.Clone();
            for (int i=0;i<80;i++)
                for (int j=1;j<=20;j++) work[i+j]^=Product(polynomial[j],work[i]);
            Array.Copy(work,80,msg,80,20);
            return msg;
        }

        static bool Flip(int x,int y,int mask)
        {
            switch (mask) {
                case 0: return (x+y)%2==0;
                case 1: return y%2==0;
                case 2: return x%3==0;
                case 3: return (x+y)%3==0;
                case 4: return (y/2+x/3)%2==0;
                case 5: return x*y%2+x*y%3==0;
                case 6: return (x*y%2+x*y%3)%2==0;
                default: return ((x+y)%2+x*y%3)%2==0;
            }
        }

        bool[,] Draw(int[] bytes,int mask)
        {
            Format(mask);
            bool[,] image=new bool[Size,Size];
            // The data stripes skip column six. Copy its timing pattern,
            // separators and both finder edges before walking the remaining pairs.
            for (int y=0;y<Size;y++) image[6,y]=layout[6,y].Value;
            int index=0;
            bool up=true;
            for (int col=Size-1;col>0;col-=2) {
                if (col==6) col--;
                for (int row=0;row<Size;row++) {
                    int y=up ? Size-1-row : row;
                    for (int x=col;x>=col-1;x--) {
                        if (layout[x,y].HasValue) image[x,y]=layout[x,y].Value;
                        else {
                            bool bit=index<800 && (bytes[index/8]&(128>>(index%8)))!=0;
                            image[x,y]=bit^Flip(x,y,mask);
                            index++;
                        }
                    }
                }
                up=!up;
            }
            if (index!=807) throw new InvalidOperationException();
            return image;
        }

        static int Penalty(bool[,] image)
        {
            int score=0,dark=0;
            for (int axis=0;axis<2;axis++)
                for (int i=0;i<Size;i++) {
                    int run=0,pattern=0;
                    bool last=false;
                    for (int j=0;j<Size;j++) {
                        bool bit=axis==0 ? image[i,j] : image[j,i];
                        run=last==bit ? run+1 : 1;
                        last=bit;
                        if (run>=5) score+=run==5 ? 3 : 1;
                        pattern=((pattern<<1)|(bit ? 1 : 0))&2047;
                        if (j>=10 && (pattern==0x05d || pattern==0x5d0)) score+=40;
                        if (axis==0) {
                            if (bit) dark++;
                            if (i>0 && j>0 && image[i-1,j]==bit && image[i,j-1]==bit &&
                                image[i-1,j-1]==bit) score+=3;
                        }
                    }
                }
            return score+10*(Math.Abs(20*dark-10*Size*Size)/(Size*Size));
        }

        internal static bool[,] Modules(string url)
        {
            var qr=new PairingQr();
            var bytes=Encode(url);
            int best=Int32.MaxValue;
            bool[,] winner=null;
            for (int mask=0;mask<8;mask++) {
                var image=qr.Draw(bytes,mask);
                int score=Penalty(image);
                if (score<best) { winner=image; best=score; }
            }
            return winner;
        }

        internal static BitmapSource Image(string url)
        {
            var modules=Modules(url);
            const int width=Size+2*Quiet;
            var pixels=new byte[width*width];
            for (int y=0;y<width;y++)
                for (int x=0;x<width;x++) {
                    bool border=x<Quiet || y<Quiet || x>=Size+Quiet || y>=Size+Quiet;
                    pixels[y*width+x]=(byte)(border || !modules[x-Quiet,y-Quiet] ? 255 : 0);
                }
            var image=BitmapSource.Create(width,width,96,96,PixelFormats.Gray8,null,pixels,width);
            image.Freeze();
            return image;
        }
    }
}
