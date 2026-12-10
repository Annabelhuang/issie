
module main (
	A,
	B,
	Y2,
	Y0,
	Y1);

input bit [2:0] A;
input bit [2:0] B;
output bit [2:0] Y0;
output bit [2:0] Y1;
output bit [2:0] Y2;
wire  [1:0] S1$o1;
wire  [1:0] S2$o1;
wire  [2:0] G1;
wire  [2:0] G2;
wire  [2:0] G3;
wire  [2:0] G4;
wire  [2:0] J1;
wire  [2:0] J2;
wire S1$o0;
wire S2$o0;

assign S2$o0 = B[0:0];
assign S2$o1 = B[2:1];
assign S1$o0 = A[0:0];
assign S1$o1 = A[2:1];
assign J1 = { S2$o1,S1$o0 };
assign J2 = { S1$o1,S2$o0 };
assign G2 = J2 | J1;
assign G4 = J1 & A;
assign G1 = J1 & B;
assign G3 = B | G1;
assign Y2 = G4;
assign Y0 = G2;
assign Y1 = G3;



endmodule
